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
    public static float GunRollPct = 0.28f;
    public static float HordePct = 0.08f;
    public static float WightPct = 0.05f;
    public static float ExplosionPct = 0.90f;
    public static float CollapsePct = 0.33f;
    public static float SilencerMult = 0.5f;
    public static float QuietRadius = 45f;
    public static float GunWaitSec = 1800f;
    public static float HornChance = 0.12f;
    public static int HornMinCount = 1;
    public static int HornMaxCount = 5;
    public static float HornBikeDropPct = 0.005f;
    public static float HornWaitSec = 1800f;
    public static float NextHornTime;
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
    public static string SwearSound = "ndcDelinquentSwear";

    public static float NextGunshotTime;
    public static bool WorldEventsEnabled = true;
    public static int WorldEventStartDay = 2;
    public static float WorldEventMinHours = 2f;
    public static float WorldEventMaxHours = 4f;
    public static float WorldEventRollChance = 0.25f;
    public static float WeightStranger = 45f;
    public static float WeightKayako = 25f;
    public static float WeightFlasher = 18f;
    public static float WeightDelinquent = 12f;

    public static bool DeadQuietEnabled = true;
    public static float DeadQuietSpawnRadius = 30f;
    public static float DeadQuietVerticalRadius = 5f;
    public static int DeadQuietMaxVolumesPerTick = 2;
    public static float DeadQuietInvestigateThreshold = 0.45f;
    public static float DeadQuietDecayPerSec = 0.08f;
    public static float DeadQuietSettleSec = 13f;
    public static float DeadQuietSprintWakeM = 8f;
    public static float DeadQuietDoorNoiseM = 28f;

    public static bool ReservoirEnabled = true;
    public static int ReservoirExtraPerPlayer = 2000;
    public static float ReservoirArriveOverMin = 420f;
    public static int ReservoirMaxAlive = 120;
    public static float ReservoirPromoteM = 45f;
    public static float ReservoirDemoteM = 100f;
    public static float ReservoirSpawnMinM = 180f;
    public static float ReservoirSpawnMaxM = 220f;
    public static float ReservoirWaitingSpeed = 3f;
    public static float ReservoirCorpseSec = 2f;

    public static bool ReservoirNightActive;
    public static float ReservoirNightStartSec;
    public static int ReservoirTotalToRelease;
    public static int ReservoirReleased;
    public static readonly List<Vector2> ReservoirWaiting = new List<Vector2>();
    public static readonly List<Vector2i> CachedMegaClaims = new List<Vector2i>();
    public static float NextMegaClaimRefresh;

    public static readonly Dictionary<int, float> NextPlayerEventHours = new Dictionary<int, float>();
    public static readonly Dictionary<int, float> LastPlayerSightTime = new Dictionary<int, float>();
    public static readonly Dictionary<int, StalkerState> Stalkers = new Dictionary<int, StalkerState>();
    public static readonly Dictionary<int, StealthState> ZombieStealth = new Dictionary<int, StealthState>();
    public static readonly HashSet<int> InfHuntNoBreak = new HashSet<int>();
    public static readonly HashSet<int> BikeDropZRiders = new HashSet<int>();
    public static readonly HashSet<int> ReservoirActiveIds = new HashSet<int>();
    public static readonly HashSet<int> DelinquentForcedAggro = new HashSet<int>();
    public static readonly Dictionary<int, List<int>> KayakoDogs = new Dictionary<int, List<int>>();
    public static readonly Dictionary<string, float> ClingerPlayerCooldown = new Dictionary<string, float>();
    public static float NextGlobalSwearTime;
    public class StealthState
    {
        public float Suspicion;
        public float LastStimulusTime;
        public Vector3 LastHeardPos;
    }

    public class StalkerState
    {
        public bool UsedSightCall;
        public bool UsedCloseCall;
        public int KayakoScreamsUsed;
        public float NextKayakoScreamTime;
        public float NextSwearTime;
        public float NextSpiderSummonTime;
        public Vector3i? LastDoorPos;
        public float LastVaultTime;
    }

    public void InitMod(Mod modInstance)
    {
        ModPath = modInstance.Path;
        LoadConfig();
        Harmony harmony = new Harmony("com.ndc.romerobehavior");
        Type[] types = Assembly.GetExecutingAssembly().GetTypes();
        for (int i = 0; i != types.Length; i++)
        {
            Type t = types[i];
            if (t.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
            try
            {
                harmony.CreateClassProcessor(t).Patch();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NDC_RomeroBehavior] Skipped patch {t.Name}: {ex.Message}");
            }
        }
        Debug.Log("[NDC_RomeroBehavior] Initialized.");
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
                WightPct = F(flag, "wightPct", WightPct);
                ExplosionPct = F(flag, "explosionPct", ExplosionPct);
                CollapsePct = F(flag, "collapsePct", CollapsePct);
                SilencerMult = F(flag, "silencerMult", SilencerMult);
                QuietRadius = F(flag, "quietRadius", QuietRadius);
                GunWaitSec = F(flag, "waitSec", GunWaitSec);
            }
            else if (id == "hornSpawn")
            {
                HornChance = F(flag, "chance", HornChance);
                HornMinCount = Mathf.Max(1, Mathf.RoundToInt(F(flag, "minCount", HornMinCount)));
                HornMaxCount = Mathf.Max(HornMinCount, Mathf.RoundToInt(F(flag, "maxCount", HornMaxCount)));
                HornBikeDropPct = F(flag, "bikeDropPct", HornBikeDropPct);
                HornWaitSec = F(flag, "waitSec", HornWaitSec);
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
                SwearSound = flag.Attribute("swearSound")?.Value ?? SwearSound;
            }
            else if (id == "worldEvents")
            {
                WorldEventsEnabled = !string.Equals(flag.Attribute("enabled")?.Value, "false", StringComparison.OrdinalIgnoreCase);
                WorldEventStartDay = Mathf.Max(1, Mathf.RoundToInt(F(flag, "startDay", WorldEventStartDay)));
                WorldEventMinHours = F(flag, "minGameHours", WorldEventMinHours);
                WorldEventMaxHours = Mathf.Max(WorldEventMinHours, F(flag, "maxGameHours", WorldEventMaxHours));
                WorldEventRollChance = Mathf.Clamp01(F(flag, "rollChance", WorldEventRollChance));
                WeightStranger = Mathf.Max(0f, F(flag, "strangerW", WeightStranger));
                WeightKayako = Mathf.Max(0f, F(flag, "kayakoW", WeightKayako));
                WeightFlasher = Mathf.Max(0f, F(flag, "flasherW", WeightFlasher));
                WeightDelinquent = Mathf.Max(0f, F(flag, "delinquentW", WeightDelinquent));
            }
            else if (id == "deadQuiet")
            {
                DeadQuietEnabled = !string.Equals(flag.Attribute("enabled")?.Value, "false", StringComparison.OrdinalIgnoreCase);
                DeadQuietSpawnRadius = F(flag, "spawnRadius", DeadQuietSpawnRadius);
                DeadQuietVerticalRadius = F(flag, "verticalRadius", DeadQuietVerticalRadius);
                DeadQuietMaxVolumesPerTick = Mathf.Max(1, Mathf.RoundToInt(F(flag, "maxVolumesPerTick", DeadQuietMaxVolumesPerTick)));
                DeadQuietInvestigateThreshold = F(flag, "investigateThreshold", DeadQuietInvestigateThreshold);
                DeadQuietDecayPerSec = F(flag, "decayPerSec", DeadQuietDecayPerSec);
                DeadQuietSettleSec = F(flag, "settleSec", DeadQuietSettleSec);
                DeadQuietSprintWakeM = F(flag, "sprintWakeM", DeadQuietSprintWakeM);
                DeadQuietDoorNoiseM = F(flag, "doorNoiseM", DeadQuietDoorNoiseM);
            }
            else if (id == "hordeReservoir")
            {
                ReservoirEnabled = !string.Equals(flag.Attribute("enabled")?.Value, "false", StringComparison.OrdinalIgnoreCase);
                ReservoirExtraPerPlayer = Mathf.Max(0, Mathf.RoundToInt(F(flag, "extraPerPlayer", ReservoirExtraPerPlayer)));
                ReservoirArriveOverMin = Mathf.Max(0f, F(flag, "arriveOverMin", ReservoirArriveOverMin));
                ReservoirMaxAlive = Mathf.Max(1, Mathf.RoundToInt(F(flag, "maxAlive", ReservoirMaxAlive)));
                ReservoirPromoteM = F(flag, "promoteM", ReservoirPromoteM);
                ReservoirDemoteM = Mathf.Max(ReservoirPromoteM + 10f, F(flag, "demoteM", ReservoirDemoteM));
                ReservoirSpawnMinM = F(flag, "spawnMinM", ReservoirSpawnMinM);
                ReservoirSpawnMaxM = Mathf.Max(ReservoirSpawnMinM + 5f, F(flag, "spawnMaxM", ReservoirSpawnMaxM));
                ReservoirWaitingSpeed = Mathf.Max(0.2f, F(flag, "waitingSpeed", ReservoirWaitingSpeed));
                ReservoirCorpseSec = Mathf.Max(0f, F(flag, "corpseSec", ReservoirCorpseSec));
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

    public static bool IsDelinquent(Entity e)
    {
        string cls = e?.EntityClass?.entityClassName;
        return !string.IsNullOrEmpty(cls)
            && string.Equals(cls, "ndcStalkerDelinquent", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsStalker(EntityAlive ea) => IsStalkerSeries(ea);

    public static bool IsManagedZombie(EntityAlive ea) =>
        ea is EntityZombie && !IsStalkerSeries(ea);

    public static bool IsTerrainStoneMaterial(string matId)
    {
        if (string.IsNullOrEmpty(matId)) return false;
        return string.Equals(matId, "Mstone", StringComparison.OrdinalIgnoreCase)
            || string.Equals(matId, "MoreStone", StringComparison.OrdinalIgnoreCase)
            || string.Equals(matId, "Mboulder", StringComparison.OrdinalIgnoreCase)
            || string.Equals(matId, "Mbedrock", StringComparison.OrdinalIgnoreCase)
            || string.Equals(matId, "Mstone_scrap", StringComparison.OrdinalIgnoreCase)
            || string.Equals(matId, "MstoneNoGlue", StringComparison.OrdinalIgnoreCase);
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

    public static void SetCorpseSeconds(EntityAlive ea, float seconds)
    {
        if (ea == null || 0f >= seconds) return;
        FieldInfo fi = ea.GetType().GetField("timeStayAfterDeath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (fi == null) return;
        if (fi.FieldType == typeof(int)) fi.SetValue(ea, Mathf.Max(1, Mathf.RoundToInt(seconds)));
        else if (fi.FieldType == typeof(float)) fi.SetValue(ea, seconds);
    }

    public static void RefreshMegaClaims()
    {
        float now = Time.unscaledTime;
        if (NextMegaClaimRefresh > now) return;
        NextMegaClaimRefresh = now + 5f;
        CachedMegaClaims.Clear();
        string path = Path.Combine(GameIO.GetSaveGameDir(), "ndc_megaclaims.txt");
        if (!File.Exists(path)) return;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] p = line.Split(',');
            if (p.Length == 3 && int.TryParse(p[0], out int cx) && int.TryParse(p[2], out int cz))
                CachedMegaClaims.Add(new Vector2i(cx, cz));
        }
    }

    public static bool IsInsideMegaClaim(float x, float z, int halfSpan = 175)
    {
        RefreshMegaClaims();
        int ix = Mathf.FloorToInt(x);
        int iz = Mathf.FloorToInt(z);
        for (int i = 0; i != CachedMegaClaims.Count; i++)
        {
            Vector2i c = CachedMegaClaims[i];
            if (halfSpan >= Math.Abs(ix - c.x) && halfSpan >= Math.Abs(iz - c.y))
                return true;
        }
        return false;
    }

    public static Vector3 PushOutsideMegaClaim(Vector3 pos, int halfSpan = 175, int pushSpan = 178)
    {
        RefreshMegaClaims();
        int x = Mathf.FloorToInt(pos.x);
        int z = Mathf.FloorToInt(pos.z);
        for (int i = 0; i != CachedMegaClaims.Count; i++)
        {
            Vector2i c = CachedMegaClaims[i];
            int dx = x - c.x;
            int dz = z - c.y;
            if (Math.Abs(dx) > halfSpan || Math.Abs(dz) > halfSpan) continue;

            int newX = x;
            int newZ = z;
            if (Math.Abs(dx) >= Math.Abs(dz))
                newX = c.x + (dx >= 0 ? pushSpan : -pushSpan);
            else
                newZ = c.y + (dz >= 0 ? pushSpan : -pushSpan);
            return new Vector3(newX + 0.5f, pos.y, newZ + 0.5f);
        }
        return pos;
    }
    public static void PulseStandingSleepers(World world, Vector3 noisePos, float horizRadius)
    {
        if (!DeadQuietEnabled || world == null || 0f >= horizRadius) return;
        float vRad = DeadQuietVerticalRadius + 1f;
        var near = world.GetEntitiesInBounds(null, BoundsUtils.BoundsForMinMax(
            noisePos.x - horizRadius, noisePos.y - vRad, noisePos.z - horizRadius,
            noisePos.x + horizRadius, noisePos.y + vRad, noisePos.z + horizRadius));
        for (int i = 0; i != near.Count; i++)
        {
            if (!(near[i] is EntityZombie ez) || ez.IsDead() || ez.Crouching) continue;
            if (!ZombieStealth.TryGetValue(ez.entityId, out var st))
            {
                st = new StealthState();
                ZombieStealth[ez.entityId] = st;
            }
            st.Suspicion = Mathf.Max(st.Suspicion, DeadQuietInvestigateThreshold + 0.05f);
            st.LastStimulusTime = Time.time;
            st.LastHeardPos = noisePos;
            if (ez.GetAttackTarget() == null)
                ez.SetInvestigatePosition(noisePos, 300, false);
        }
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
            Vector3 pos = PushOutsideMegaClaim(origin + new Vector3(Mathf.Cos(angle) * dist, 1f, Mathf.Sin(angle) * dist));
            int groundY = world.GetHeight(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.z));
            pos.y = groundY > 1 ? groundY + 1 : origin.y + 1f;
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

    public static bool HasNearbyZombie(World world, Vector3 origin, float radius)
    {
        var near = world.GetEntitiesInBounds(null, BoundsUtils.BoundsForMinMax(
            origin.x - radius, origin.y - 20f, origin.z - radius,
            origin.x + radius, origin.y + 20f, origin.z + radius));
        for (int i = 0; i != near.Count; i++)
        {
            if (near[i] is EntityZombie ez && !ez.IsDead()) return true;
        }
        return false;
    }

    public static void SpawnClassGroupAt(Vector3 origin, string className, int count, string customName = null, bool rollBikeDrop = false)
    {
        World world = GameManager.Instance?.World;
        if (world == null || count <= 0) return;
        int cid = EntityClass.FromString(className);
        if (cid == 0) cid = EntityClass.FromString("zombieBoe");
        bool stalkerExempt = className.IndexOf("stalker", StringComparison.OrdinalIgnoreCase) != -1;
        EntityPlayer target = world.GetClosestPlayer(origin.x, origin.y, origin.z, 0, SenseRadius);
        int luckyIdx = rollBikeDrop && HornBikeDropPct > UnityEngine.Random.value
            ? UnityEngine.Random.Range(0, count)
            : -1;

        for (int i = 0; i != count; i++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float dist = UnityEngine.Random.Range(28f, 40f);
            Vector3 raw = origin + new Vector3(Mathf.Cos(angle) * dist, 1f, Mathf.Sin(angle) * dist);
            Vector3 pos = stalkerExempt ? raw : PushOutsideMegaClaim(raw);
            int groundY = world.GetHeight(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.z));
            pos.y = groundY > 1 ? groundY + 1 : origin.y + 1f;
            Entity spawned = EntityFactory.CreateEntity(cid, pos);
            if (spawned is EntityAlive ea)
            {
                if (!string.IsNullOrEmpty(customName)) ea.SetEntityName(customName);
                world.SpawnEntityInWorld(ea);
                if (target != null && !string.Equals(className, "ndcStalkerDelinquent", StringComparison.OrdinalIgnoreCase))
                    ea.SetAttackTarget(target, 600);
                if (i == luckyIdx) BikeDropZRiders.Add(ea.entityId);
            }
        }
    }

    public static void TryRollNoiseTrigger(World world, Vector3 origin, float screamerChance, float hordeChance)
    {
        if (world == null || NextGunshotTime > Time.time) return;
        if (HasNearbyZombie(world, origin, QuietRadius)) return;

        float roll = UnityEngine.Random.value;
        bool fired = false;
        if (hordeChance > roll)
        {
            SpawnScoutsAt(origin, 4);
            fired = true;
        }
        else if ((hordeChance + screamerChance) > roll)
        {
            SpawnScoutsAt(origin, 1);
            fired = true;
        }

        if (fired)
        {
            NextGunshotTime = Time.time + GunWaitSec;
            if (WightPct > UnityEngine.Random.value)
                SpawnClassGroupAt(origin, "zombieWightFeral", 2);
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
        if (bm && RomeroBehaviorMod.ReservoirCorpseSec > 0f)
            RomeroBehaviorMod.SetCorpseSeconds(__instance, RomeroBehaviorMod.ReservoirCorpseSec);

        if (!__instance.IsSleeping)
            __instance.Crouching = false;

        if (!bm && __instance.motion.y > 0.08f)
            __instance.motion.y = 0f;

        if (!bm && RomeroBehaviorMod.DeadQuietEnabled)
            TickStealth(__instance, world);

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

    private static void TickStealth(EntityAlive z, World world)
    {
        if (!RomeroBehaviorMod.ZombieStealth.TryGetValue(z.entityId, out var st))
        {
            st = new RomeroBehaviorMod.StealthState();
            RomeroBehaviorMod.ZombieStealth[z.entityId] = st;
        }

        float dt = Time.deltaTime;
        bool stimulated = false;
        EntityPlayer nearest = world.GetClosestPlayer(z, RomeroBehaviorMod.DeadQuietSpawnRadius, false);
        if (nearest != null && !nearest.IsDead())
        {
            float dist = Vector3.Distance(z.position, nearest.position);
            float dy = Math.Abs(nearest.position.y - z.position.y);
            bool sameFloorSprint = RomeroBehaviorMod.DeadQuietSprintWakeM >= dist
                && RomeroBehaviorMod.DeadQuietVerticalRadius >= dy
                && !nearest.Crouching
                && nearest.MovementRunning;
            float stealthPct = 1f;
            object stealthBox = nearest.Stealth;
            PropertyInfo vp = stealthBox.GetType().GetProperty("ValuePercent", BindingFlags.Public | BindingFlags.Instance);
            if (vp != null && vp.GetValue(stealthBox) is float fvp) stealthPct = fvp;
            bool spotted = z.CanSee(nearest) && stealthPct >= 0.30f;
            if (sameFloorSprint || spotted)
            {
                st.Suspicion = Mathf.Min(1f, st.Suspicion + (spotted ? 0.55f : 0.40f) * dt);
                st.LastStimulusTime = Time.time;
                st.LastHeardPos = nearest.position;
                stimulated = true;
            }
        }

        if (!stimulated)
        {
            st.Suspicion = Mathf.Max(0f, st.Suspicion - RomeroBehaviorMod.DeadQuietDecayPerSec * dt);
            if (0.01f >= st.Suspicion
                && z.GetAttackTarget() != null
                && (Time.time - st.LastStimulusTime) >= RomeroBehaviorMod.DeadQuietSettleSec)
            {
                z.SetAttackTarget(null, 0);
            }
            return;
        }

        if (st.Suspicion >= RomeroBehaviorMod.DeadQuietInvestigateThreshold && 0.90f > st.Suspicion)
        {
            if (z.GetAttackTarget() == null)
                z.SetInvestigatePosition(st.LastHeardPos, 160, false);
        }
        else if (st.Suspicion >= 0.90f && nearest != null)
        {
            z.SetAttackTarget(nearest, 400);
        }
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
        if (bv.Block == null || actor == null) return;
        foreach (MethodInfo mi in bv.Block.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (mi.Name != "OnBlockActivated") continue;
            ParameterInfo[] ps = mi.GetParameters();
            object[] args = new object[ps.Length];
            bool compatible = true;
            for (int i = 0; i != ps.Length; i++)
            {
                Type pt = ps[i].ParameterType;
                if (pt == typeof(string)) args[i] = cmd;
                else if (pt.IsAssignableFrom(world.GetType())) args[i] = world;
                else if (pt == typeof(int)) args[i] = 0;
                else if (pt == typeof(Vector3i)) args[i] = pos;
                else if (pt == typeof(BlockValue)) args[i] = bv;
                else if (pt.IsAssignableFrom(actor.GetType())) args[i] = actor;
                else if (pt.IsValueType) args[i] = Activator.CreateInstance(pt);
                else { compatible = false; break; }
            }
            if (!compatible) continue;
            try { mi.Invoke(bv.Block, args); } catch { }
            return;
        }
    }

    internal static void HitBlockSafe(World world, Vector3i pos, BlockValue bv, int dmg, int actorId)
    {
        if (bv.Block == null) return;
        foreach (MethodInfo mi in bv.Block.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (mi.Name != "DamageBlock") continue;
            ParameterInfo[] ps = mi.GetParameters();
            object[] args = new object[ps.Length];
            int intSeen = 0;
            for (int i = 0; i != ps.Length; i++)
            {
                Type pt = ps[i].ParameterType;
                if (typeof(WorldBase).IsAssignableFrom(pt)) args[i] = world;
                else if (pt == typeof(Vector3i)) args[i] = pos;
                else if (pt == typeof(BlockValue)) args[i] = bv;
                else if (pt == typeof(int))
                {
                    args[i] = intSeen == 0 ? 0 : (intSeen == 1 ? dmg : actorId);
                    intSeen++;
                }
                else if (pt == typeof(bool)) args[i] = false;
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

        string cls = s.EntityClass?.entityClassName ?? "";
        if (string.Equals(cls, "ndcStalkerDelinquent", StringComparison.OrdinalIgnoreCase))
        {
            if (Time.time >= st.NextSwearTime && Time.time >= RomeroBehaviorMod.NextGlobalSwearTime)
            {
                st.NextSwearTime = Time.time + UnityEngine.Random.Range(14f, 22f);
                RomeroBehaviorMod.NextGlobalSwearTime = Time.time + 4.5f;
                Audio.Manager.BroadcastPlay(s, RomeroBehaviorMod.SwearSound);
            }
            if (!RomeroBehaviorMod.DelinquentForcedAggro.Contains(s.entityId))
            {
                s.SetAttackTarget(null, 0);
                Vector3i aheadBlk = new Vector3i(s.position + s.GetForwardVector() * 1.15f);
                BlockValue abv = world.GetBlock(aheadBlk);
                if (!abv.isair)
                {
                    string mat = abv.Block?.blockMaterial?.id ?? "";
                    if (!RomeroBehaviorMod.IsTerrainStoneMaterial(mat))
                        HitBlockSafe(world, aheadBlk, abv, 18, s.entityId);
                }
            }
            return;
        }
        if (string.Equals(cls, "ndcStalkerCrawlerScreamer", StringComparison.OrdinalIgnoreCase))
        {
            for (int pi = 0; pi != world.Players.list.Count; pi++)
            {
                EntityPlayer pl = world.Players.list[pi];
                if (pl == null || pl.IsDead() || pl.Buffs == null) continue;
                if (2.5f >= Vector3.Distance(s.position, pl.position))
                {
                    string key = s.entityId + ":" + pl.entityId;
                    if (!RomeroBehaviorMod.ClingerPlayerCooldown.TryGetValue(key, out float readyAt) || Time.time >= readyAt)
                    {
                        RomeroBehaviorMod.ClingerPlayerCooldown[key] = Time.time + 180f;
                        pl.Buffs.AddBuff("buffNdcClingerGrip");
                    }
                }
            }
            if (2 > st.KayakoScreamsUsed && Time.time >= st.NextKayakoScreamTime)
            {
                EntityPlayer victim = world.GetClosestPlayer(s, RomeroBehaviorMod.SightCallM, false);
                if (victim != null && s.CanSee(victim))
                {
                    st.KayakoScreamsUsed++;
                    st.NextKayakoScreamTime = Time.time + 12f;
                    Audio.Manager.BroadcastPlay(s, RomeroBehaviorMod.AttackCallSound);
                    RomeroBehaviorMod.SpawnClassGroupAt(s.position, "animalZombieVulture", 2);
                }
            }
            return;
        }
        if (string.Equals(cls, "ndcStalkerSpiderScreamer", StringComparison.OrdinalIgnoreCase))
        {
            if (!RomeroBehaviorMod.KayakoDogs.TryGetValue(s.entityId, out var dogIds))
            {
                dogIds = new List<int>();
                RomeroBehaviorMod.KayakoDogs[s.entityId] = dogIds;
            }
            for (int di = dogIds.Count - 1; di >= 0; di--)
            {
                Entity de = world.GetEntity(dogIds[di]);
                if (!(de is EntityAlive dea) || dea.IsDead())
                    dogIds.RemoveAt(di);
            }

            EntityPlayer prey = world.GetClosestPlayer(s, 30f, false);
            if (prey != null && !prey.IsDead())
            {
                bool needsHeight = (prey.position.y + 2.5f) > s.position.y;
                if (needsHeight && Time.time - st.LastVaultTime > 3.0f)
                {
                    Vector3 away = (s.position - prey.position);
                    away.y = 0f;
                    if (away.sqrMagnitude > 0.01f) away.Normalize();
                    s.motion.x = away.x * 0.35f;
                    s.motion.z = away.z * 0.35f;
                    s.motion.y = 0.72f;
                    st.LastVaultTime = Time.time;
                }
                if (3 > dogIds.Count && Time.time >= st.NextSpiderSummonTime && s.CanSee(prey))
                {
                    int toSpawn = 3 - dogIds.Count;
                    int dogCid = EntityClass.FromString("animalZombieDog");
                    Audio.Manager.BroadcastPlay(s, RomeroBehaviorMod.AttackCallSound);
                    for (int k = 0; k != toSpawn; k++)
                    {
                        float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                        Vector3 dp = s.position + new Vector3(Mathf.Cos(ang) * 3f, 0.5f, Mathf.Sin(ang) * 3f);
                        int gy = world.GetHeight(Mathf.FloorToInt(dp.x), Mathf.FloorToInt(dp.z));
                        dp.y = gy > 1 ? gy + 1 : s.position.y + 1f;
                        if (EntityFactory.CreateEntity(dogCid, dp) is EntityAlive dog)
                        {
                            world.SpawnEntityInWorld(dog);
                            dog.SetAttackTarget(prey, 600);
                            dogIds.Add(dog.entityId);
                        }
                    }
                    st.NextSpiderSummonTime = Time.time + 300f;
                }
            }
            return;
        }

        if (!string.Equals(cls, "ndcStalker", StringComparison.OrdinalIgnoreCase)) return;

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
                        if (tgt != null)
                        {
                            ez.SetAttackTarget(tgt, 600);
                            if (RomeroBehaviorMod.IsDelinquent(ez))
                                RomeroBehaviorMod.DelinquentForcedAggro.Add(ez.entityId);
                        }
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
        if (RomeroBehaviorMod.IsDelinquent(__instance) && _damageSource != null && _damageSource.getEntityId() > 0)
            RomeroBehaviorMod.DelinquentForcedAggro.Add(__instance.entityId);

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

[HarmonyPatch]
public static class Patch_DamageBlock
{
    private static bool IsInLandClaim(World w, Vector3i pos)
    {
        return RomeroBehaviorMod.IsInsideMegaClaim(pos.x, pos.z);
    }
    static MethodBase TargetMethod()
    {
        foreach (MethodInfo mi in typeof(Block).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (mi.Name == "DamageBlock" && mi.GetParameters().Length >= 5)
                return mi;
        }
        return null;
    }

    private static Vector3i ExtractPos(object blockValueRef, EntityAlive fallback)
    {
        if (blockValueRef != null)
        {
            Type t = blockValueRef.GetType();
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (f.FieldType == typeof(Vector3i) && f.GetValue(blockValueRef) is Vector3i fv)
                    return fv;
            }
            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (p.PropertyType == typeof(Vector3i) && p.CanRead && p.GetValue(blockValueRef) is Vector3i pv)
                    return pv;
            }
        }
        return fallback != null ? new Vector3i(fallback.position) : Vector3i.zero;
    }
    static bool Prefix(WorldBase _world, object _blockValueRef, BlockValue _blockValue, ref int _damagePoints, int _entityIdThatDamaged)
    {
        EntityAlive ea = _world.GetEntity(_entityIdThatDamaged) as EntityAlive;
        World w = GameManager.Instance?.World;
        Vector3i blockPos = ExtractPos(_blockValueRef, ea);
        if (ea is EntityPlayer && Patch_OnUpdateLive.IsDoorBlock(_blockValue.Block) && w != null)
            RomeroBehaviorMod.PulseStandingSleepers(w, blockPos.ToVector3Center(), RomeroBehaviorMod.DeadQuietDoorNoiseM);

        bool delinquent = RomeroBehaviorMod.IsDelinquent(ea);
        if (!delinquent && !RomeroBehaviorMod.IsManagedZombie(ea)) return true;

        if (Mathf.FloorToInt(ea.position.y) - 1 > blockPos.y)
        {
            _damagePoints = 0;
            return false;
        }
        string matId = _blockValue.Block?.blockMaterial?.id ?? "";
        if (RomeroBehaviorMod.IsTerrainStoneMaterial(matId))
        {
            _damagePoints = 0;
            return false;
        }
        if (delinquent) return true;

        if (RomeroBehaviorMod.InfHuntNoBreak.Contains(ea.entityId))
        {
            _damagePoints = 0;
            return false;
        }
        if (IsInLandClaim(w, blockPos))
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
        RomeroBehaviorMod.Stalkers.Remove(__instance.entityId);
        RomeroBehaviorMod.ZombieStealth.Remove(__instance.entityId);
        RomeroBehaviorMod.ReservoirActiveIds.Remove(__instance.entityId);
        RomeroBehaviorMod.DelinquentForcedAggro.Remove(__instance.entityId);
        RomeroBehaviorMod.KayakoDogs.Remove(__instance.entityId);

        if (RomeroBehaviorMod.BikeDropZRiders.Remove(__instance.entityId))
        {
            GameManager gm = GameManager.Instance;
            if (gm != null)
            {
                ItemValue bike = ItemClass.GetItem("vehicleMotorcyclePlaceable", false);
                if (bike != null && !bike.IsEmpty())
                    gm.ItemDropServer(new ItemStack(bike, 1), __instance.position + Vector3.up * 0.5f, Vector3.zero, -1, 120f, false);
                ItemValue gas = ItemClass.GetItem("ammoGasCan", false);
                if (gas != null && !gas.IsEmpty())
                    gm.ItemDropServer(new ItemStack(gas, 1000), __instance.position + Vector3.up * 0.5f, Vector3.zero, -1, 120f, false);
            }
        }

        World world = GameManager.Instance?.World;
        string deadCls = __instance.EntityClass?.entityClassName ?? "";
        if (world != null && string.Equals(deadCls, "ndcStalkerFeralWight", StringComparison.OrdinalIgnoreCase))
        {
            Vector3 deathPos = __instance.position;
            for (int i = 0; i != world.Players.list.Count; i++)
            {
                EntityPlayer p = world.Players.list[i];
                if (p == null || p.IsDead() || p.Buffs == null) continue;
                if (2f >= Math.Abs(p.position.x - deathPos.x)
                    && 2f >= Math.Abs(p.position.y - deathPos.y)
                    && 2f >= Math.Abs(p.position.z - deathPos.z))
                {
                    float maxDur = p.Buffs.GetCustomVar("$infectionMaxDuration");
                    if (0f >= maxDur) maxDur = 25200f;
                    float cur = p.Buffs.GetCustomVar("$infectionCounter");
                    float updated = Mathf.Min(maxDur, cur + (maxDur * 0.25f));
                    p.Buffs.SetCustomVar("$infectionCounter", updated);
                    p.Buffs.SetCustomVar("infectionCounter", updated);
                    if (!p.Buffs.HasBuff("buffInfectionMain"))
                        p.Buffs.AddBuff("buffInfectionMain");
                }
            }
            return;
        }

        if (!string.Equals(deadCls, "ndcStalker", StringComparison.OrdinalIgnoreCase) || world == null) return;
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
[HarmonyPatch]
public static class Patch_GunshotNoise
{
    static MethodBase TargetMethod()
    {
        foreach (MethodInfo mi in typeof(ItemActionRanged).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (mi.Name == "ExecuteAction")
                return mi;
        }
        foreach (MethodInfo mi in typeof(ItemAction).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (mi.Name == "ExecuteAction")
                return mi;
        }
        return null;
    }
    static void Postfix(ItemActionData _actionData, bool _bReleased)
    {
        if (_bReleased || !(_actionData is ItemActionRanged.ItemActionDataRanged ranged)) return;
        EntityPlayer shooter = ranged.invData?.holdingEntity as EntityPlayer;
        World world = GameManager.Instance?.World;
        if (shooter == null || world == null) return;

        bool silenced = false;
        ItemValue held = ranged.invData?.itemValue;
        FieldInfo modsField = held?.GetType().GetField("Modifications", BindingFlags.Public | BindingFlags.Instance);
        if (modsField?.GetValue(held) is ItemValue[] mods)
        {
            for (int i = 0; i != mods.Length; i++)
            {
                string modName = mods[i]?.ItemClass?.GetItemName() ?? "";
                if (modName.IndexOf("Silencer", StringComparison.OrdinalIgnoreCase) != -1
                    || modName.IndexOf("Suppressor", StringComparison.OrdinalIgnoreCase) != -1)
                {
                    silenced = true;
                    break;
                }
            }
        }

        float mult = silenced ? RomeroBehaviorMod.SilencerMult : 1f;
        RomeroBehaviorMod.PulseStandingSleepers(world, shooter.position, RomeroBehaviorMod.DeadQuietDoorNoiseM * mult);
        RomeroBehaviorMod.TryRollNoiseTrigger(
            world,
            shooter.position,
            RomeroBehaviorMod.GunRollPct * mult,
            RomeroBehaviorMod.HordePct * mult);
    }
}

[HarmonyPatch(typeof(GameManager), "ExplosionServer")]
public static class Patch_ExplosionNoise
{
    static void Postfix(Vector3 _worldPos)
    {
        World world = GameManager.Instance?.World;
        RomeroBehaviorMod.PulseStandingSleepers(world, _worldPos, RomeroBehaviorMod.DeadQuietDoorNoiseM);
        RomeroBehaviorMod.TryRollNoiseTrigger(
            world,
            _worldPos,
            RomeroBehaviorMod.ExplosionPct,
            RomeroBehaviorMod.HordePct);
    }
}

[HarmonyPatch(typeof(StabilityCalculator), "CalcPhysicsStabilityToFall")]
public static class Patch_CollapseNoise
{
    static void Postfix(Vector3i _pos, List<Vector3i> __result)
    {
        if (__result == null || __result.Count == 0) return;
        World world = GameManager.Instance?.World;
        RomeroBehaviorMod.TryRollNoiseTrigger(
            world,
            _pos.ToVector3Center(),
            RomeroBehaviorMod.CollapsePct,
            0f);
    }
}

[HarmonyPatch]
public static class Patch_VehicleHornNoise
{
    static MethodBase TargetMethod()
    {
        foreach (MethodInfo mi in typeof(Audio.Manager).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
        {
            if (mi.Name != "BroadcastPlay") continue;
            ParameterInfo[] ps = mi.GetParameters();
            if (ps.Length >= 2 && ps[0].ParameterType == typeof(Entity) && ps[1].ParameterType == typeof(string))
                return mi;
        }
        return null;
    }

    static void Postfix(Entity entity, string soundGroupName)
    {
        if (entity == null || string.IsNullOrEmpty(soundGroupName)) return;
        if (soundGroupName.IndexOf("horn", StringComparison.OrdinalIgnoreCase) == -1) return;
        World world = GameManager.Instance?.World;
        if (world == null || RomeroBehaviorMod.NextHornTime > Time.time) return;

        if (RomeroBehaviorMod.HornChance > UnityEngine.Random.value)
        {
            int count = UnityEngine.Random.Range(RomeroBehaviorMod.HornMinCount, RomeroBehaviorMod.HornMaxCount + 1);
            RomeroBehaviorMod.SpawnClassGroupAt(entity.position, "zombieBiker", count, "Z Rider", true);
            RomeroBehaviorMod.NextHornTime = Time.time + RomeroBehaviorMod.HornWaitSec;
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

[HarmonyPatch(typeof(World), "TickEntities")]
public static class Patch_RomeroWorldEvents
{
    private static float _nextPoll;

    static void Postfix(World __instance)
    {
        if (!RomeroBehaviorMod.WorldEventsEnabled || __instance == null || __instance.Players.list.Count == 0) return;
        if (_nextPoll > Time.unscaledTime) return;
        _nextPoll = Time.unscaledTime + 5f;

        float gameHours = __instance.worldTime / 1000f;
        int day = GameUtils.WorldTimeToDays(__instance.worldTime);
        if (RomeroBehaviorMod.WorldEventStartDay > day) return;

        int hour = (int)GameUtils.WorldTimeToHours(__instance.worldTime);
        bool nightBoost = hour >= 19 || 6 > hour;
        float mult = nightBoost ? 2f : 1f;
        float wS = RomeroBehaviorMod.WeightStranger * mult;
        float wK = RomeroBehaviorMod.WeightKayako * mult;
        float wF = RomeroBehaviorMod.WeightFlasher * mult;
        float wD = RomeroBehaviorMod.WeightDelinquent * mult;
        float total = wS + wK + wF + wD;
        if (0f >= total) return;

        for (int i = 0; i != __instance.Players.list.Count; i++)
        {
            EntityPlayer p = __instance.Players.list[i];
            if (p == null || p.IsDead()) continue;

            if (!RomeroBehaviorMod.NextPlayerEventHours.TryGetValue(p.entityId, out float due))
            {
                RomeroBehaviorMod.NextPlayerEventHours[p.entityId] = gameHours
                    + UnityEngine.Random.Range(RomeroBehaviorMod.WorldEventMinHours, RomeroBehaviorMod.WorldEventMaxHours);
                continue;
            }
            if (due > gameHours) continue;

            RomeroBehaviorMod.NextPlayerEventHours[p.entityId] = gameHours
                + UnityEngine.Random.Range(RomeroBehaviorMod.WorldEventMinHours, RomeroBehaviorMod.WorldEventMaxHours);

            if (UnityEngine.Random.value > RomeroBehaviorMod.WorldEventRollChance * mult) continue;

            float pick = UnityEngine.Random.Range(0f, total);
            if (wS > pick)
                RomeroBehaviorMod.SpawnClassGroupAt(p.position, "ndcStalker", 1, "Stranger");
            else if ((wS + (wK * 0.5f)) > pick)
                RomeroBehaviorMod.SpawnClassGroupAt(p.position, "ndcStalkerCrawlerScreamer", 1, "Clinger");
            else if ((wS + wK) > pick)
                RomeroBehaviorMod.SpawnClassGroupAt(p.position, "ndcStalkerSpiderScreamer", 1, "Kayako Saeki");
            else if ((wS + wK + wF) > pick)
                RomeroBehaviorMod.SpawnClassGroupAt(p.position, "ndcStalkerFeralWight", 1, "Flasher");
            else
                RomeroBehaviorMod.SpawnClassGroupAt(p.position, "ndcStalkerDelinquent", 5, "Shady Delinquent");
        }
    }
}

[HarmonyPatch(typeof(SleeperVolume), "UpdatePlayerTouched")]
public static class Patch_DeadQuietSleepers
{
    private static int _tickFrame = -1;
    private static int _touchedThisTick;

    static bool Prefix(SleeperVolume __instance, World _world, EntityPlayer _playerTouched)
    {
        if (!RomeroBehaviorMod.DeadQuietEnabled || __instance == null || _world == null || _playerTouched == null) return true;
        if (_tickFrame != Time.frameCount)
        {
            _tickFrame = Time.frameCount;
            _touchedThisTick = 0;
        }
        Vector3 center = (__instance.BoxMin.ToVector3() + __instance.BoxMax.ToVector3()) * 0.5f;
        float dx = Math.Abs(_playerTouched.position.x - center.x);
        float dz = Math.Abs(_playerTouched.position.z - center.z);
        float dy = Math.Abs(_playerTouched.position.y - center.y);
        float horiz = Mathf.Sqrt(dx * dx + dz * dz);
        if (horiz > RomeroBehaviorMod.DeadQuietSpawnRadius || dy > RomeroBehaviorMod.DeadQuietVerticalRadius)
            return false;
        if (_touchedThisTick >= RomeroBehaviorMod.DeadQuietMaxVolumesPerTick)
            return false;
        _touchedThisTick++;
        return true;
    }
}

[HarmonyPatch(typeof(World), "TickEntities")]
public static class Patch_HordeReservoir
{
    private static readonly string[] NightPool =
    {
        "zombieBoe", "zombieJoe", "zombieSteve", "zombieYo",
        "zombieArlene", "zombieMarlene", "zombieNurse", "zombieJanitor"
    };
    private const int MaxPromotesPerTick = 4;
    private static float _lastTick;

    static void Postfix(World __instance)
    {
        if (!RomeroBehaviorMod.ReservoirEnabled || __instance == null || __instance.Players.list.Count == 0) return;
        float now = Time.unscaledTime;
        float dt = _lastTick > 0f ? Mathf.Min(now - _lastTick, 2f) : 0f;
        if (1f > dt && _lastTick > 0f) return;
        _lastTick = now;

        if (!RomeroBehaviorMod.IsBloodMoonActive())
        {
            if (RomeroBehaviorMod.ReservoirNightActive)
            {
                RomeroBehaviorMod.ReservoirNightActive = false;
                RomeroBehaviorMod.ReservoirWaiting.Clear();
                RomeroBehaviorMod.ReservoirActiveIds.Clear();
            }
            return;
        }

        if (!RomeroBehaviorMod.ReservoirNightActive)
        {
            RomeroBehaviorMod.ReservoirNightActive = true;
            RomeroBehaviorMod.ReservoirNightStartSec = now;
            RomeroBehaviorMod.ReservoirTotalToRelease = __instance.Players.list.Count * RomeroBehaviorMod.ReservoirExtraPerPlayer;
            RomeroBehaviorMod.ReservoirReleased = 0;
            RomeroBehaviorMod.ReservoirWaiting.Clear();
        }

        float arriveSec = RomeroBehaviorMod.ReservoirArriveOverMin * 60f;
        int shouldRelease = arriveSec > 0f
            ? Mathf.Min(RomeroBehaviorMod.ReservoirTotalToRelease, Mathf.FloorToInt(RomeroBehaviorMod.ReservoirTotalToRelease * ((now - RomeroBehaviorMod.ReservoirNightStartSec) / arriveSec)))
            : RomeroBehaviorMod.ReservoirTotalToRelease;

        while (shouldRelease > RomeroBehaviorMod.ReservoirReleased)
        {
            EntityPlayer p = __instance.Players.list[UnityEngine.Random.Range(0, __instance.Players.list.Count)];
            if (p != null && !p.IsDead())
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float r = UnityEngine.Random.Range(RomeroBehaviorMod.ReservoirSpawnMinM, RomeroBehaviorMod.ReservoirSpawnMaxM);
                Vector3 outside = RomeroBehaviorMod.PushOutsideMegaClaim(
                    new Vector3(p.position.x + Mathf.Cos(ang) * r, p.position.y, p.position.z + Mathf.Sin(ang) * r));
                RomeroBehaviorMod.ReservoirWaiting.Add(new Vector2(outside.x, outside.z));
            }
            RomeroBehaviorMod.ReservoirReleased++;
        }

        var stale = new List<int>();
        foreach (int id in RomeroBehaviorMod.ReservoirActiveIds)
        {
            Entity e = __instance.GetEntity(id);
            if (!(e is EntityAlive ea) || ea.IsDead()) { stale.Add(id); continue; }
            bool inClaim = RomeroBehaviorMod.IsInsideMegaClaim(ea.position.x, ea.position.z);
            if (!inClaim && __instance.GetClosestPlayer(ea, RomeroBehaviorMod.ReservoirDemoteM, false) == null)
            {
                RomeroBehaviorMod.ReservoirWaiting.Add(new Vector2(ea.position.x, ea.position.z));
                __instance.RemoveEntity(id, EnumRemoveEntityReason.Despawned);
                stale.Add(id);
            }
        }
        for (int i = 0; i != stale.Count; i++) RomeroBehaviorMod.ReservoirActiveIds.Remove(stale[i]);

        int liveEnemies = 0;
        var all = __instance.Entities?.list;
        if (all != null)
        {
            for (int i = 0; i != all.Count; i++)
                if (all[i] is EntityEnemy ee && !ee.IsDead()) liveEnemies++;
        }

        int promotedThisTick = 0;
        for (int i = RomeroBehaviorMod.ReservoirWaiting.Count - 1; i >= 0; i--)
        {
            Vector2 wp = RomeroBehaviorMod.ReservoirWaiting[i];
            EntityPlayer target = __instance.GetClosestPlayer(wp.x, 60f, wp.y, 0, 1000f);
            if (target == null || target.IsDead()) continue;
            Vector2 toPlayer = new Vector2(target.position.x - wp.x, target.position.z - wp.y);
            float dist = toPlayer.magnitude;
            if (dist > 0.5f)
            {
                wp += (toPlayer / dist) * (RomeroBehaviorMod.ReservoirWaitingSpeed * dt);
                RomeroBehaviorMod.ReservoirWaiting[i] = wp;
            }

            if (RomeroBehaviorMod.ReservoirMaxAlive > liveEnemies && MaxPromotesPerTick > promotedThisTick)
            {
                Vector3 pos = RomeroBehaviorMod.PushOutsideMegaClaim(new Vector3(wp.x, target.position.y, wp.y));
                pos.y = __instance.GetHeight(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.z)) + 1;
                int cid = EntityClass.FromString(NightPool[UnityEngine.Random.Range(0, NightPool.Length)]);
                if (EntityFactory.CreateEntity(cid, pos) is EntityAlive spawned)
                {
                    RomeroBehaviorMod.SetCorpseSeconds(spawned, RomeroBehaviorMod.ReservoirCorpseSec);
                    __instance.SpawnEntityInWorld(spawned);
                    spawned.SetAttackTarget(target, 600);
                    RomeroBehaviorMod.ReservoirActiveIds.Add(spawned.entityId);
                    RomeroBehaviorMod.ReservoirWaiting.RemoveAt(i);
                    liveEnemies++;
                    promotedThisTick++;
                }
            }
        }
    }
}