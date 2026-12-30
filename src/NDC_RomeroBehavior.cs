using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using UnityEngine;

public class RomeroBehaviorMod : IModApi
{
    public static string ModPath;
    public static string BmMode = "auto";
    public static float NormalWalk = 0.05f;
    public static float FeralWalk = 0.12f;
    public static float BmFastWalk = 0.24f;
    public static float StalkerWalk = 0.14f;
    public static float GunRollPct = 0.22f;
    public static float HordePct = 0.06f;
    public static float QuietRadius = 45f;
    public static float GunWaitSec = 3600f;
    public static float InfHuntPct = 75f;
    public static float ScanMeters = 50f;
    public static float SenseRadius = 120f;
    public static float ClaimLosSec = 60f;
    public static float StalkerAllyRadius = 5f;
    public static float SightCallM = 10f;
    public static float AttackCallM = 2f;
    public static float MaxJumpM = 4f;
    public static int SwarmCount = 3;
    public static string SightCallSound = "ndcStalkerWhistle";
    public static string AttackCallSound = "zombiefemalescoutalert";

    public static float NextGunshotTime;
    public static readonly Dictionary<int, float> LastPlayerSightTime = new Dictionary<int, float>();
    public static readonly Dictionary<int, StalkerState> Stalkers = new Dictionary<int, StalkerState>();
    public static readonly HashSet<int> InfHuntNoBreak = new HashSet<int>();

    public class StalkerState
    {
        public bool UsedSightCall;
        public bool UsedCloseCall;
        public Vector3i? LastDoorPos;
        public float LastVaultTime;
    }

    public void InitMod(Mod modInstance)
    {
        ModPath = modInstance.Path;
        LoadConfig();
        new Harmony("com.ndc.romerobehavior").PatchAll(Assembly.GetExecutingAssembly());
    }

    private static float F(XElement el, string attr, float fallback)
    {
        var a = el?.Attribute(attr);
        return a != null && float.TryParse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }

    private static void LoadConfig()
    {
        string path = Path.Combine(ModPath, "Config", "romero_settings.xml");
        if (!File.Exists(path)) return;
        XDocument doc = XDocument.Load(path);
        foreach (XElement flag in doc.Descendants("flag"))
        {
            string id = flag.Attribute("id")?.Value;
            if (id == "bmActive") BmMode = flag.Attribute("mode")?.Value ?? "auto";
            else if (id == "speeds")
            {
                NormalWalk = F(flag, "normalWalk", NormalWalk);
                FeralWalk = F(flag, "feralWalk", FeralWalk);
                BmFastWalk = F(flag, "bmFastWalk", BmFastWalk);
                StalkerWalk = F(flag, "stalkerWalk", StalkerWalk);
            }
            else if (id == "gunRollPct")
            {
                GunRollPct = F(flag, "val", GunRollPct);
                HordePct = F(flag, "hordePct", HordePct);
                QuietRadius = F(flag, "quietRadius", QuietRadius);
                GunWaitSec = F(flag, "waitSec", GunWaitSec);
            }
            else if (id == "infHuntPct")
            {
                InfHuntPct = F(flag, "infHuntPct", InfHuntPct);
                ScanMeters = F(flag, "scanMeters", ScanMeters);
                SenseRadius = F(flag, "senseRadius", SenseRadius);
            }
            else if (id == "claimLosSec")
            {
                ClaimLosSec = F(flag, "claimLosSec", ClaimLosSec);
                StalkerAllyRadius = F(flag, "stalkerAllyRadius", StalkerAllyRadius);
            }
            else if (id == "stalker")
            {
                SightCallM = F(flag, "sightCallM", SightCallM);
                AttackCallM = F(flag, "attackCallM", AttackCallM);
                MaxJumpM = F(flag, "maxJumpM", MaxJumpM);
                SwarmCount = Mathf.Max(1, Mathf.RoundToInt(F(flag, "swarmCount", SwarmCount)));
                SightCallSound = flag.Attribute("sightCallSound")?.Value ?? SightCallSound;
                AttackCallSound = flag.Attribute("attackCallSound")?.Value ?? AttackCallSound;
            }
        }
    }
    public static bool IsBloodMoonActive()
    {
        if (string.Equals(BmMode, "true", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(BmMode, "false", StringComparison.OrdinalIgnoreCase)) return false;
        return SkyManager.IsBloodMoonVisible();
    }

    public static bool AllowInternalScreamerSpawn;

    public static bool IsStalkerSeries(Entity e)
    {
        string cls = e?.EntityClass?.entityClassName;
        return !string.IsNullOrEmpty(cls)
            && cls.IndexOf("stalker", StringComparison.OrdinalIgnoreCase) != -1;
    }

    public static bool IsStalker(EntityAlive ea) => IsStalkerSeries(ea);

    public static bool IsManagedZombie(EntityAlive ea) =>
        ea is EntityZombie && !IsStalkerSeries(ea);

    public static bool IsInsideMegaClaim(Vector3 worldPos, int halfSpan = 175)
    {
        string path = Path.Combine(GameIO.GetSaveGameDir(), "ndc_megaclaims.txt");
        if (!File.Exists(path)) return false;

        int x = Mathf.FloorToInt(worldPos.x);
        int z = Mathf.FloorToInt(worldPos.z);
        foreach (string line in File.ReadAllLines(path))
        {
            string[] p = line.Split(',');
            if (p.Length == 3
                && int.TryParse(p[0], out int cx)
                && int.TryParse(p[2], out int cz)
                && Math.Abs(x - cx) <= halfSpan
                && Math.Abs(z - cz) <= halfSpan)
            {
                return true;
            }
        }
        return false;
    }

    public static bool HasAcidBuff(EntityAlive ea)
    {
        if (ea?.Buffs?.ActiveBuffs == null) return false;
        for (int i = 0; i != ea.Buffs.ActiveBuffs.Count; i++)
        {
            string name = ea.Buffs.ActiveBuffs[i].BuffName;
            if (string.IsNullOrEmpty(name)) continue;
            if (string.Equals(name, "buffNdcAcidBurn", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "buffElementalWaterAcid", StringComparison.OrdinalIgnoreCase)
                || name.IndexOf("acid", StringComparison.OrdinalIgnoreCase) != -1)
                return true;
        }
        return false;
    }

    public static float GetInfectionPct(EntityPlayer p)
    {
        if (p?.Buffs == null) return 0f;
        float cur = p.Buffs.GetCustomVar("$infectionCounter");
        float max = p.Buffs.GetCustomVar("$infectionMaxDuration");
        if (max == 0f || cur == 0f) return 0f;
        return Mathf.Clamp((cur / max) * 100f, 0f, 100f);
    }

   public static Vector3 PushOutsideMegaClaim(Vector3 pos, int halfSpan = 175, int pushSpan = 178)
    {
        string path = Path.Combine(GameIO.GetSaveGameDir(), "ndc_megaclaims.txt");
        if (!File.Exists(path)) return pos;

        int x = Mathf.FloorToInt(pos.x);
        int z = Mathf.FloorToInt(pos.z);
        foreach (string line in File.ReadAllLines(path))
        {
            string[] p = line.Split(',');
            if (p.Length != 3
                || !int.TryParse(p[0], out int cx)
                || !int.TryParse(p[2], out int cz)) continue;

            int dx = x - cx;
            int dz = z - cz;
            if (Math.Abs(dx) > halfSpan || Math.Abs(dz) > halfSpan) continue;

            int newX = x;
            int newZ = z;
            if (Math.Abs(dx) >= Math.Abs(dz))
                newX = cx + (dx >= 0 ? pushSpan : -pushSpan);
            else
                newZ = cz + (dz >= 0 ? pushSpan : -pushSpan);
            return new Vector3(newX + 0.5f, pos.y, newZ + 0.5f);
        }
        return pos;
    }

    public static void SpawnScoutsAt(Vector3 origin, int count)
    {
        World world = GameManager.Instance?.World;
        if (world == null) return;
        int scoutId = EntityClass.FromString("zombieScreamer");
        EntityPlayer target = world.GetClosestPlayer(origin.x, origin.y, origin.z, 0, SenseRadius);
        for (int i = 0; i != count; i++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float dist = UnityEngine.Random.Range(28f, 40f);
            Vector3 raw = origin + new Vector3(Mathf.Cos(angle) * dist, 1f, Mathf.Sin(angle) * dist);
            Vector3 pos = PushOutsideMegaClaim(raw);
            int y = world.GetHeight(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.z)) + 1;
            pos.y = y;
            Entity spawned = EntityFactory.CreateEntity(scoutId, pos);
            if (spawned != null)
            {
                AllowInternalScreamerSpawn = true;
                try { world.SpawnEntityInWorld(spawned); }
                finally { AllowInternalScreamerSpawn = false; }
                if (target != null && spawned is EntityAlive ea)
                    ea.SetAttackTarget(target, 600);
            }
        }
    }
}

[HarmonyPatch(typeof(EntityAlive), "GetMoveSpeed")]
public static class Patch_GetMoveSpeed
{
    static void Postfix(EntityAlive __instance, ref float __result)
    {
        if (RomeroBehaviorMod.IsStalker(__instance))
        {
            __result = RomeroBehaviorMod.StalkerWalk;
            return;
        }
        if (!RomeroBehaviorMod.IsManagedZombie(__instance)) return;

        bool bm = RomeroBehaviorMod.IsBloodMoonActive();
        string cls = __instance.EntityClass?.entityClassName ?? "";
        bool feral = cls.IndexOf("Feral", StringComparison.OrdinalIgnoreCase) != -1
                  || cls.IndexOf("Radiated", StringComparison.OrdinalIgnoreCase) != -1;
        __result = bm
            ? RomeroBehaviorMod.BmFastWalk
            : (feral ? RomeroBehaviorMod.FeralWalk : RomeroBehaviorMod.NormalWalk);
    }
}
[HarmonyPatch(typeof(EntityAlive), "OnUpdateLive")]
public static class Patch_OnUpdateLive
{
    static void Postfix(EntityAlive __instance)
    {
        World world = GameManager.Instance?.World;
        if (world == null || __instance.IsDead()) return;

        if (RomeroBehaviorMod.IsStalker(__instance))
        {
            TickStalker(__instance, world);
            return;
        }
        if (!RomeroBehaviorMod.IsManagedZombie(__instance)) return;

        bool bm = RomeroBehaviorMod.IsBloodMoonActive();

        if (!__instance.IsSleeping)
            __instance.Crouching = false;

        if (!bm && __instance.motion.y > 0.08f)
            __instance.motion.y = 0f;

        EntityPlayer target = __instance.GetAttackTarget() as EntityPlayer;
        if (target != null && __instance.CanSee(target))
        {
            RomeroBehaviorMod.LastPlayerSightTime[__instance.entityId] = Time.time;
            RomeroBehaviorMod.InfHuntNoBreak.Remove(__instance.entityId);
        }

        if (bm)
        {
            Vector3i ahead = new Vector3i(__instance.position + __instance.GetForwardVector() * 1.1f);
            BlockValue bv = world.GetBlock(ahead);
            if (IsUnlockedClosedDoor(world, ahead, bv))
                ToggleDoor(world, ahead, bv, "open", __instance);
        }

        EntityPlayer highestInf = null;
        float bestInf = 0f;
        for (int i = 0; i != world.Players.list.Count; i++)
        {
            EntityPlayer p = world.Players.list[i];
            if (p == null || p.IsDead()) continue;
            float dist = Vector3.Distance(__instance.position, p.position);
            if (dist > RomeroBehaviorMod.SenseRadius) continue;

            float inf = RomeroBehaviorMod.GetInfectionPct(p);
            if (inf > bestInf)
            {
                bestInf = inf;
                highestInf = p;
            }
            if (inf > RomeroBehaviorMod.InfHuntPct && RomeroBehaviorMod.ScanMeters >= dist)
            {
                __instance.SetAttackTarget(p, 600);
                if (!__instance.CanSee(p))
                    RomeroBehaviorMod.InfHuntNoBreak.Add(__instance.entityId);
            }
        }
        if (highestInf != null && bestInf > 0f && __instance.GetAttackTarget() == null)
            __instance.SetAttackTarget(highestInf, 200);
    }

    internal static bool IsDoorBlock(Block b)
    {
        string n = b?.GetBlockName();
        return !string.IsNullOrEmpty(n) && n.IndexOf("Door", StringComparison.OrdinalIgnoreCase) != -1;
    }

    internal static bool IsDoorOpenMeta(byte meta) => (meta & 4) != 0;

    internal static bool IsUnlockedClosedDoor(World world, Vector3i pos, BlockValue bv)
    {
        if (!IsDoorBlock(bv.Block) || IsDoorOpenMeta(bv.meta)) return false;
        object te = world.GetTileEntity(pos);
        if (te is ILockable lockable && lockable.IsLocked()) return false;
        return true;
    }

    internal static void ToggleDoor(World world, Vector3i pos, BlockValue bv, string cmd, EntityAlive actor)
    {
        if (bv.Block == null) return;
        foreach (MethodInfo mi in bv.Block.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (mi.Name != "OnBlockActivated") continue;
            ParameterInfo[] ps = mi.GetParameters();
            object[] args = new object[ps.Length];
            for (int i = 0; i != ps.Length; i++)
            {
                Type pt = ps[i].ParameterType;
                if (pt == typeof(string)) args[i] = cmd;
                else if (typeof(WorldBase).IsAssignableFrom(pt)) args[i] = world;
                else if (pt == typeof(int)) args[i] = 0;
                else if (pt == typeof(Vector3i)) args[i] = pos;
                else if (pt == typeof(BlockValue)) args[i] = bv;
                else if (typeof(EntityAlive).IsAssignableFrom(pt)) args[i] = actor;
            }
            mi.Invoke(bv.Block, args);
            return;
        }
    }

    private static void TickStalker(EntityAlive s, World world)
    {
        if (!RomeroBehaviorMod.Stalkers.TryGetValue(s.entityId, out var st))
        {
            st = new RomeroBehaviorMod.StalkerState();
            RomeroBehaviorMod.Stalkers[s.entityId] = st;
        }

        if (s.isCollidedHorizontally && Time.time - st.LastVaultTime > 2.5f)
        {
            s.motion.y = Mathf.Clamp(0.24f * RomeroBehaviorMod.MaxJumpM, 0.45f, 1.0f);
            st.LastVaultTime = Time.time;
        }

        Vector3i ahead = new Vector3i(s.position + s.GetForwardVector() * 1.1f);
        BlockValue bv = world.GetBlock(ahead);
        if (IsUnlockedClosedDoor(world, ahead, bv))
        {
            ToggleDoor(world, ahead, bv, "open", s);
            st.LastDoorPos = ahead;
        }
        else if (st.LastDoorPos.HasValue)
        {
            Vector3 doorCenter = st.LastDoorPos.Value.ToVector3Center();
            if (Vector3.Distance(s.position, doorCenter) >= 2.0f)
            {
                bool allyNear = false;
                var nearby = world.GetEntitiesInBounds(s, BoundsUtils.BoundsForMinMax(
                    doorCenter.x - RomeroBehaviorMod.StalkerAllyRadius, doorCenter.y - 2f, doorCenter.z - RomeroBehaviorMod.StalkerAllyRadius,
                    doorCenter.x + RomeroBehaviorMod.StalkerAllyRadius, doorCenter.y + 3f, doorCenter.z + RomeroBehaviorMod.StalkerAllyRadius));
                for (int i = 0; i != nearby.Count; i++)
                {
                    if (nearby[i] is EntityZombie ez && ez.entityId != s.entityId && !ez.IsDead())
                    {
                        allyNear = true;
                        EntityAlive tgt = s.GetAttackTarget();
                        if (tgt != null) ez.SetAttackTarget(tgt, 600);
                    }
                }
                if (!allyNear)
                {
                    BlockValue dbv = world.GetBlock(st.LastDoorPos.Value);
                    if (IsDoorBlock(dbv.Block) && IsDoorOpenMeta(dbv.meta))
                        ToggleDoor(world, st.LastDoorPos.Value, dbv, "close", s);
                }
                st.LastDoorPos = null;
            }
        }

        EntityPlayer nearest = world.GetClosestPlayer(s, RomeroBehaviorMod.SightCallM, false);
        if (nearest == null) return;
        float dist = Vector3.Distance(s.position, nearest.position);
        if (!st.UsedSightCall && RomeroBehaviorMod.SightCallM >= dist && s.CanSee(nearest))
        {
            st.UsedSightCall = true;
            Audio.Manager.BroadcastPlay(s, RomeroBehaviorMod.SightCallSound);
            RomeroBehaviorMod.SpawnScoutsAt(s.position, 1);
        }
        else if (!st.UsedCloseCall && RomeroBehaviorMod.AttackCallM >= dist)
        {
            st.UsedCloseCall = true;
            Audio.Manager.BroadcastPlay(s, RomeroBehaviorMod.AttackCallSound);
            RomeroBehaviorMod.SpawnScoutsAt(s.position, 2);
        }
    }
}

[HarmonyPatch(typeof(EntityAlive), "DamageEntity")]
public static class Patch_DamageEntity
{
    static void Postfix(EntityAlive __instance, DamageSource _damageSource, int _strength, bool _criticalHit)
    {
        if (!RomeroBehaviorMod.IsManagedZombie(__instance) || RomeroBehaviorMod.IsBloodMoonActive()) return;
        bool isHead = _damageSource.GetEntityDamageBodyPart(__instance) == EnumBodyPartHit.Head;
        string dtName = _damageSource.damageType.ToString();
        bool isBleed = dtName.IndexOf("Bleed", StringComparison.OrdinalIgnoreCase) != -1
                    || dtName.IndexOf("BloodLoss", StringComparison.OrdinalIgnoreCase) != -1;
        bool bypass = isHead
            || dtName.IndexOf("Heat", StringComparison.OrdinalIgnoreCase) != -1
            || dtName.IndexOf("Electrical", StringComparison.OrdinalIgnoreCase) != -1
            || dtName.IndexOf("Explos", StringComparison.OrdinalIgnoreCase) != -1
            || RomeroBehaviorMod.HasAcidBuff(__instance);
        if (isBleed || !bypass)
        {
            if (1 > __instance.Health) __instance.Health = 1;
        }
    }
}

[HarmonyPatch(typeof(Block), "DamageBlock")]
public static class Patch_DamageBlock
{
    private static readonly MethodInfo ClaimMethod =
        typeof(World).GetMethod("IsLandProtectionValidForPos", new[] { typeof(Vector3i), typeof(PersistentPlayerData) })
        ?? typeof(World).GetMethod("IsLandProtectedBlock");

    private static bool IsInLandClaim(World w, Vector3i pos)
    {
        if (w == null || ClaimMethod == null) return false;
        var ps = ClaimMethod.GetParameters();
        object[] args = ps.Length == 1 ? new object[] { pos } : new object[ps.Length];
        if (ps.Length > 0) args[0] = pos;
        object res = ClaimMethod.Invoke(w, args);
        return res is bool b && (ClaimMethod.Name == "IsLandProtectedBlock" ? b : !b);
    }

    static bool Prefix(WorldBase _world, Vector3i _blockPos, BlockValue _blockValue, ref int _damagePoints, int _entityIdThatDamaged)
    {
        EntityAlive ea = _world.GetEntity(_entityIdThatDamaged) as EntityAlive;
        if (!RomeroBehaviorMod.IsManagedZombie(ea)) return true;

        if (Mathf.FloorToInt(ea.position.y) - 1 > _blockPos.y)
        {
            _damagePoints = 0;
            return false;
        }
        string matId = _blockValue.Block?.blockMaterial?.id ?? "";
        if (matId.IndexOf("stone", StringComparison.OrdinalIgnoreCase) != -1
            || matId.IndexOf("rock", StringComparison.OrdinalIgnoreCase) != -1)
        {
            _damagePoints = 0;
            return false;
        }
        if (RomeroBehaviorMod.InfHuntNoBreak.Contains(ea.entityId))
        {
            _damagePoints = 0;
            return false;
        }
        World w = GameManager.Instance?.World;
        if (IsInLandClaim(w, _blockPos))
        {
            if (Patch_OnUpdateLive.IsDoorBlock(_blockValue.Block))
            {
                _damagePoints = 0;
                return false;
            }
            bool recentSight = RomeroBehaviorMod.LastPlayerSightTime.TryGetValue(ea.entityId, out float t)
                && RomeroBehaviorMod.ClaimLosSec >= (Time.time - t);
            if (!recentSight)
            {
                _damagePoints = 0;
                return false;
            }
        }
        return true;
    }
}

[HarmonyPatch(typeof(EntityAlive), "OnEntityDeath")]
public static class Patch_OnEntityDeath
{
    static void Postfix(EntityAlive __instance)
    {
        RomeroBehaviorMod.LastPlayerSightTime.Remove(__instance.entityId);
        RomeroBehaviorMod.InfHuntNoBreak.Remove(__instance.entityId);
        if (!RomeroBehaviorMod.IsStalker(__instance)) return;
        RomeroBehaviorMod.Stalkers.Remove(__instance.entityId);

        World world = GameManager.Instance?.World;
        if (world == null) return;
        int swarmId = EntityClass.FromString("ndcStalkerInsectSwarm");
        for (int i = 0; i != RomeroBehaviorMod.SwarmCount; i++)
        {
            float angle = (Mathf.PI * 2f / RomeroBehaviorMod.SwarmCount) * i;
            Vector3 pos = __instance.position + new Vector3(Mathf.Cos(angle) * 0.8f, 0.5f, Mathf.Sin(angle) * 0.8f);
            Entity swarm = EntityFactory.CreateEntity(swarmId, pos);
            if (swarm != null) world.SpawnEntityInWorld(swarm);
        }
    }
}

[HarmonyPatch(typeof(ItemActionAttack), "ExecuteAction")]
public static class Patch_GunshotNoise
{
    static void Postfix(ItemActionData _actionData, bool _bReleased)
    {
        if (_bReleased || !(_actionData is ItemActionRanged.ItemActionDataRanged ranged)) return;
        EntityPlayer shooter = ranged.invData?.holdingEntity as EntityPlayer;
        World world = GameManager.Instance?.World;
        if (shooter == null || world == null || RomeroBehaviorMod.NextGunshotTime > Time.time) return;

        float r = RomeroBehaviorMod.QuietRadius;
        var near = world.GetEntitiesInBounds(shooter, BoundsUtils.BoundsForMinMax(
            shooter.position.x - r, shooter.position.y - 20f, shooter.position.z - r,
            shooter.position.x + r, shooter.position.y + 20f, shooter.position.z + r));
        for (int i = 0; i != near.Count; i++)
        {
            if (near[i] is EntityZombie ez && !ez.IsDead()) return;
        }

        float roll = UnityEngine.Random.value;
        if (RomeroBehaviorMod.HordePct > roll)
        {
            RomeroBehaviorMod.SpawnScoutsAt(shooter.position, 4);
            RomeroBehaviorMod.NextGunshotTime = Time.time + RomeroBehaviorMod.GunWaitSec;
        }
        else if ((RomeroBehaviorMod.HordePct + RomeroBehaviorMod.GunRollPct) > roll)
        {
            RomeroBehaviorMod.SpawnScoutsAt(shooter.position, 1);
            RomeroBehaviorMod.NextGunshotTime = Time.time + RomeroBehaviorMod.GunWaitSec;
        }
    }
}

[HarmonyPatch(typeof(World), "SpawnEntityInWorld")]
public static class Patch_BlockExternalScreamers
{
    static bool Prefix(Entity _entity)
    {
        if (_entity == null) return true;
        if (RomeroBehaviorMod.AllowInternalScreamerSpawn) return true;
        if (RomeroBehaviorMod.IsStalkerSeries(_entity)) return true;

        string cls = _entity.EntityClass?.entityClassName ?? "";
        if (cls.IndexOf("screamer", StringComparison.OrdinalIgnoreCase) != -1)
            return false;
        return true;
    }
}