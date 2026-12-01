// WaveSpawner.cs
// ---------------------------------------------------------------------------
// Runs the level, Typing of the Dead style. For every Encounter of the Level
// (the 5 fights listed at the top of Level.cs), in order:
//   1. RIDE: the player rides the encounter's route (on a long run a few
//      AMBUSH zombies jump into the road ahead, see RideAmbush), then stops and turns to
//      face the fight.
//   2. FIGHT: a "Wave N" banner, then the area's barrels and supply crates get
//      words (they can be typed now) and a wave of zombies comes out of the
//      area's spawn points (doors burst open), a few at a time. Or, in the
//      last area, the BOSS.
//   3. CLEARED: when every zombie is dead, the exit gate opens and the next
//      ride begins.
// After the last encounter the player wins.
//
// Wave n (encounter n) has zombiesBase + zombiesPerWave x n zombies (4 + 2n by
// default). Later waves are faster, spawn more often, and mix in special
// zombies: EXPLOSIVE ones from explosiveFirstWave, RUNNERS from
// runnerFirstWave, ARMORED ones from armoredFirstWave (see Zombie). From
// chainFirstWave on, WORD CHAIN pairs come on top of that (one more pair each
// wave): two zombies at once out of two different doors, "hunt" and "hunter", linked in
// purple (see AddChainPairs and SpawnChainPair). The first pair explains itself.
//
// It also keeps the lists of everything that can be typed (GetTypingTargets),
// which TypingController (targeting), Explosion (blasts) and the HUD use, and
// every frame it places the enemies' words on screen (LayoutLabels).
// ---------------------------------------------------------------------------
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

public class WaveSpawner : MonoBehaviour
{
    [Header("Waves")]
    [SerializeField] private int zombiesBase = 4;               // wave n spawns zombiesBase + zombiesPerWave x n
    [SerializeField] private int zombiesPerWave = 2;
    [SerializeField] private float spawnInterval = 2.0f;        // seconds between spawns in wave 1
    [SerializeField] private float spawnIntervalPerWave = 0.2f; // seconds SUBTRACTED for each later wave

    [Header("Zombies")]
    [SerializeField] private float zombieSpeed = 1.5f;          // metres per second in wave 1
    [SerializeField] private float zombieSpeedPerWave = 0.12f;  // speed ADDED for each later wave

    [Header("Explosive zombies")]
    [SerializeField] private int explosiveFirstWave = 2;        // no explosive zombies before this wave
    [SerializeField] private int explosiveStartCount = 2;       // explosive zombies in explosiveFirstWave
    [SerializeField] private int explosivePerWave = 1;          // one more explosive zombie in every later wave

    [Header("Runners")]
    [SerializeField] private int runnerFirstWave = 3;
    [SerializeField] private int runnerStartCount = 2;
    [SerializeField] private int runnersPerWave = 1;

    [Header("Armored zombies")]
    [SerializeField] private int armoredFirstWave = 4;
    [SerializeField] private int armoredStartCount = 2;
    [SerializeField] private int armoredPerWave = 1;

    [Header("New enemies (added on top of the wave's zombies)")]
    [SerializeField] private int splitterFirstWave = 2;         // each kind first comes in this wave...
    [SerializeField] private int ghostFirstWave = 2;
    [SerializeField] private int bruteFirstWave = 3;
    [SerializeField] private int spitterFirstWave = 3;
    [SerializeField] private int newEnemiesPerWave = 1;         // ...then this many more of them (any kind) every later wave

    [Header("Map view")]
    [SerializeField] private int[] mapViewWaves = { 2, 4 };     // in these waves the camera rises to a view over the whole area (CameraDirector)

    [Header("Word chains")]
    [SerializeField] private int chainFirstWave = 2;            // no WORD CHAIN pairs (hunt + hunter) before this wave
    [SerializeField] private int chainStartCount = 1;           // pairs in chainFirstWave
    [SerializeField] private int chainPerWave = 1;              // one more pair in every later wave

    [Header("Onboarding")]
    [SerializeField] private bool guidedFirstWave = false; // Normal only: wave 1 teaches the game (GuidedIntro)

    [Header("Endless Mode")]
    [SerializeField] private bool endlessMode = false;
    [SerializeField, Min(1)] private int endlessDifficultyCapWave = 10;
    [SerializeField, Min(3)] private int endlessMaxBaseZombiesPerWave = 24;
    [SerializeField, Min(0)] private int endlessMaxChainPairs = 3;
    [SerializeField, Min(0f)] private float endlessWaveBreakSeconds = 2f;
    [SerializeField, Min(0.1f)] private float endlessMaxZombieSpeed = 2.5f;

    [Header("Endless: pace and bosses")]
    [SerializeField, Min(1)] private int endlessSpecialGrowthWaves = 5; // each special kind: 1 in its first wave, +1 every this many waves after
    [SerializeField, Min(0)] private int endlessBossEveryWaves = 10;    // every this many waves is a BOSS fight (0 = never)
    [SerializeField, Min(0f)] private float endlessBossHealthGrowth = 0.4f; // each later boss has this much more health (+40%, +80%...)
    private const int HydraFirstWave = 15;    // THE HYDRA (Hydra.cs): wave 15, then every 10 waves (25, 35...)
    private const int HydraEveryWaves = 10;
    private Hydra hydra;

    // A quick way to try a late wave: the web page's address ends in ?wave=15
    // (or &wave=15). Such a run does not count for records or the leaderboard.
    public static bool IsTestRun { get; private set; }

    private static int TestStartWave()
    {
        IsTestRun = false;
        string url = Application.absoluteURL;
        int at = string.IsNullOrEmpty(url) ? -1 : url.IndexOf("wave=", System.StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return 1;
        }
        int end = at + 5;
        while (end < url.Length && char.IsDigit(url[end])) end++;
        int wave;
        if (int.TryParse(url.Substring(at + 5, end - at - 5), out wave) && wave > 1)
        {
            IsTestRun = true;
            return Mathf.Min(wave, 200);
        }
        return 1;
    }

    [Header("Endless: snipers on the stands")]
    [SerializeField, Min(1)] private int sniperFirstWave = 6;    // the first wave with a SNIPER (Zombie: shoots from the stands)
    [SerializeField, Min(1)] private int sniperEveryWaves = 5;   // one more sniper every this many waves after that
    [SerializeField, Min(0)] private int sniperMax = 3;          // never more in one wave
    [SerializeField, Min(1f)] private float sniperBulletSeconds = 7f;    // a sniper bullet's flight time in its first wave (longer = slower bullet)...
    [SerializeField, Min(1f)] private float sniperBulletMinSeconds = 5f; // ...it shortens by 0.08 s a wave, never below this. (The adaptive difficulty still scales the bullet's speed: EnergyOrb uses Powers.EnemySpeedFactor.)

    [Header("Endless: rush from the tunnel behind the player")]
    [SerializeField, Min(1)] private int rearFirstWave = 5;     // the first wave with a REAR RUSH (zombies out of the tunnel behind the player)
    [SerializeField, Min(1)] private int rearEveryWaves = 2;    // then every this many waves
    [SerializeField, Min(0)] private int rearMax = 4;           // zombies in one rush at most
    
    [Header("Crowding")]
    [SerializeField] private int maxOnScreen = 5;          // zombies alive at once at the designed level (more for fast typists, fewer for slow ones)

    [Header("Boss")]
    [SerializeField] private string bossName = "SUBJECT ZERO";

    [Header("References (wired in the scene)")]
    [SerializeField] private Zombie zombiePrefab;
    public int NormalBiteDamage => zombiePrefab != null ? zombiePrefab.NormalBiteDamage : 0;
    [SerializeField] private Transform player;
    [SerializeField] private HUD hud;
    [SerializeField] private Level level;

    private const float MinSpawnInterval = 0.8f; // the spawn interval never goes below this
    private const float PackStagger = 0.6f;      // seconds between the zombies of one pack
    private const float PackLaneWidth = 2.2f;    // metres between the lanes of a pack's zombies (side by side: their words never touch)
    private const float BannerSeconds = 2f;      // how long the "Wave N" banner stays up
    private const float GateSeconds = 1.5f;      // time for a gate to open before the ride goes on

    private readonly List<Zombie> aliveZombies = new List<Zombie>();
    private readonly List<ITypingTarget> typingTargets = new List<ITypingTarget>();
    private readonly List<SupplyCrate> activeCrates = new List<SupplyCrate>();
    private readonly List<Vector3> threatPositions = new List<Vector3>();

    private RailMover rail;          // on the Player object
    private Boss boss;               // the current boss, or null
    private readonly List<EnergyOrb> strayOrbs = new List<EnergyOrb>(); // acid globs from SPITTERS, still in the air
    private int normalSpawns;        // normal zombies spawned so far (every few is a SHIFTER on Hard / Extreme typing)

    // Every zombie that is currently alive.
    public List<Zombie> AliveZombies
    {
        get { return aliveZombies; }
    }

    // The barrels of the area being fought (Explosion sets them off).
    public List<Barrel> ActiveBarrels { get; } = new List<Barrel>();

    // The supply crates of the area being fought: the scene's energy crates, and a medkit dropped this wave (DropMedkit).
    public List<SupplyCrate> ActiveCrates
    {
        get { return activeCrates; }
    }

    // Kinds of zombie the player has already met this run, and whether a WORD
    // CHAIN pair has come yet. A wave that brings new ones introduces them one
    // at a time before the rest of it (IntroduceNewKinds).
    private readonly HashSet<ZombieKind> seenKinds = new HashSet<ZombieKind>();
    private bool chainSeen;

    // True while a fight is on (after its banner, until its gate opens): the health word can be offered.
    private bool fightOn;
    private bool healthOfferedThisWave;

#if UNITY_EDITOR
    private bool currentWaveActive;
    private bool debugCompletingWave;
    private bool debugBossFightActive;

    public bool CanCompleteCurrentWaveForDebug
    {
        get
        {
            return currentWaveActive
                && !debugCompletingWave
                && (!debugBossFightActive || (boss != null && boss.IsAlive));
        }
    }
#endif

    // How many zombies may be alive at once: a wave waits to send more until
    // some are shot, so the screen never fills with words. Follows the
    // player's measured speed (ADAPTIVE DIFFICULTY).
    private int MaxOnScreen
    {
        get { return Mathf.Clamp(Mathf.RoundToInt(maxOnScreen + 2f * DynamicDifficulty.Pressure), 3, maxOnScreen + 3); }
    }

    // The boss being fought, or null.
    public Boss CurrentBoss
    {
        get { return boss; }
    }

    // The encounter being ridden to or fought (null before the level starts),
    // and its wave number (1 = the first).
    public Encounter CurrentEncounter { get; private set; }
    public int CurrentWave { get; private set; }
    public bool IsEndlessMode { get { return endlessMode; } }

    // True in the waves listed in mapViewWaves: once the player stops there,
    // the camera rises to show the whole area (see CameraDirector).
    public bool IsMapViewWave
    {
        get { return CurrentEncounter != null && System.Array.IndexOf(mapViewWaves, CurrentWave) >= 0; }
    }

    // Used by zombies, barrels... to create their word.
    public HUD Hud
    {
        get { return hud; }
    }

    // Where the player is and which way they face (for analytics positions).
    public Vector3 PlayerPosition
    {
        get { return player.position; }
    }

    public float PlayerYaw
    {
        get { return player.eulerAngles.y; }
    }

    // What the player is doing now, for analytics: "ride" (on the rails),
    // "fight" (a zombie wave, its banner and gate included), "boss", or
    // "none" (before the first ride). ENDLESS fights its bosses in the arena,
    // which is not a boss encounter, so a boss on the field also counts.
    public string PhaseName
    {
        get
        {
            if (CurrentEncounter == null)
            {
                return "none";
            }
            if (rail != null && rail.IsRiding)
            {
                return "ride";
            }
            return (CurrentEncounter.IsBossFight || boss != null) ? "boss" : "fight";
        }
    }

    // Everything the player can type right now: alive zombies that have come
    // out of their doorway (Zombie.HasEmerged: one still inside a building or
    // tunnel cannot be seen, so its word is not shown yet), the active
    // barrels and supply crates, the boss's parts, orbs and quiz answers, the
    // SPITTERS' acid globs, and the shield word while it is up.
    // The list is reused, so read it right away.
    public List<ITypingTarget> GetTypingTargets()
    {
        typingTargets.Clear();
        foreach (Zombie zombie in aliveZombies)
        {
            if (zombie != null && zombie.HasEmerged && !hiddenZombies.Contains(zombie))
            {
                typingTargets.Add(zombie); // out of its doorway and not behind cover
            }
        }
        foreach (Barrel barrel in ActiveBarrels)
        {
            if (barrel != null && barrel.IsAlive)
            {
                typingTargets.Add(barrel);
            }
        }
        foreach (SupplyCrate crate in activeCrates)
        {
            if (crate != null && crate.IsAlive)
            {
                typingTargets.Add(crate);
            }
        }
        if (boss != null && boss.IsAlive)
        {
            boss.AddTypeableParts(typingTargets);
        }
        if (hydra != null && hydra.IsAlive)
        {
            hydra.AddTypeableParts(typingTargets);
        }
        strayOrbs.RemoveAll(orb => orb == null || !orb.IsAlive);
        typingTargets.AddRange(strayOrbs);
        if (ShieldWord.Current != null && ShieldWord.Current.IsAlive)
        {
            typingTargets.Add(ShieldWord.Current); // Tab's shield word (drawn by the HUD, not in the world)
        }
        return typingTargets;
    }

    // UPPERCASE first letters of every word that can be typed right now. New
    // words avoid them, so the first key usually points at exactly one target
    // (a WORD CHAIN pair shares its first letter on purpose, see SpawnChainPair).
    public List<char> UsedFirstLetters()
    {
        List<char> used = new List<char>();
        foreach (ITypingTarget target in GetTypingTargets())
        {
            used.Add(char.ToUpperInvariant(target.Word[0]));
        }
        // Zombies still inside a doorway or behind cover keep their letter too:
        // they will be typeable in a moment, and two words must never start alike.
        foreach (Zombie zombie in aliveZombies)
        {
            if (zombie != null && (!zombie.HasEmerged || hiddenZombies.Contains(zombie)) && !string.IsNullOrEmpty(zombie.Word))
            {
                used.Add(char.ToUpperInvariant(zombie.Word[0]));
            }
        }
        return used;
    }

    // Awake (not Start): everything must be ready before GameManager can begin the waves,
    // which may happen before this object's Start. Level lists its fights in its
    // own Awake, which runs before this one (see Level's DefaultExecutionOrder).
    private void Awake()
    {
        rail = player.GetComponent<RailMover>();

        if (level == null || level.Encounters.Count == 0)
        {
            Debug.LogError("WaveSpawner: no Level with encounters is wired in the scene.");
            return;
        }

        hud.SetWave(1, level.Encounters.Count);
        rail.PlaceAt(level.StartPosition, level.StartFacing);

        foreach (Encounter encounter in level.Encounters)
        {
            encounter.OpenGateAsSpawn(); // e.g. wave 3: its gate is down, zombies come through it
        }
        BuildSpawnCover();

        // The scene's health kits stay hidden: health is a MEDKIT dropped into
        // the fight, in view, when the player is hurt (see UpdateHealthOffer).
        foreach (Encounter encounter in level.Encounters)
        {
            foreach (SupplyCrate crate in encounter.Crates)
            {
                if (crate.Kind == SupplyKind.Health)
                {
                    crate.gameObject.SetActive(false);
                }
            }
        }
    }

    private void Update()
    {
        UpdateHealthOffer();
    }

    // One MEDKIT per wave from wave 2 on, once the player has lost at least
    // what it gives back: it drops out of the sky into the fight, in view,
    // and gets its word when it lands.
    private SupplyCrate medkit; // this wave's dropped medkit, or null

    private void UpdateHealthOffer()
    {
        if (medkit != null && medkit.Landed && !medkit.IsOpened && !activeCrates.Contains(medkit) && fightOn)
        {
            ActivateProp(medkit);
            Tutorial.Once("medkit", "MEDKIT: type its word for +" + SupplyCrate.HealAmount + " health.", 6f);
        }

        GameManager game = GameManager.Instance;
        if (!fightOn || healthOfferedThisWave || game == null
            || game.State != GameState.Playing || CurrentWave < 2 || GuidedIntro.Running)
        {
            return;
        }
        if (game.Health > game.MaxHealth - SupplyCrate.HealAmount)
        {
            return;
        }
        Vector3 spot;
        if (!FindMedkitSpot(out spot))
        {
            return; // try again next frame (the camera may still be turning)
        }
        healthOfferedThisWave = true;
        medkit = SupplyCrate.DropMedkit(spot, player.position);
    }

    // A spot on open ground a few metres in front of the player, inside the
    // view and not behind anything, so the medkit is seen landing.
    private bool FindMedkitSpot(out Vector3 spot)
    {
        spot = Vector3.zero;
        Camera view = Camera.main;
        if (view == null || player == null)
        {
            return false;
        }
        Vector3 forward = view.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f)
        {
            return false;
        }
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        List<Vector3> found = new List<Vector3>();
        for (float ahead = 5f; ahead <= 10f; ahead += 1.25f)
        {
            for (float side = -4f; side <= 4.01f; side += 1f)
            {
                Vector3 probe = player.position + forward * ahead + right * side;
                RaycastHit hit;
                if (!Physics.Raycast(new Vector3(probe.x, 30f, probe.z), Vector3.down, out hit, 60f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    || hit.point.y > 0.6f || IsScenery(hit.collider))
                {
                    continue; // a roof, a wall top or a prop: not open ground
                }
                Vector3 ground = hit.point;
                Collider[] overlaps = Physics.OverlapBox(ground + Vector3.up * 0.7f, new Vector3(0.6f, 0.6f, 0.6f),
                    Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                foreach (Collider overlap in overlaps)
                {
                    if (IsScenery(overlap) || overlap.GetComponentInParent<Barrel>() != null
                        || overlap.GetComponentInParent<SupplyCrate>() != null)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked)
                {
                    continue;
                }
                Vector3 onScreen = view.WorldToViewportPoint(ground + Vector3.up * 0.5f);
                if (onScreen.z <= 0f || onScreen.x < 0.18f || onScreen.x > 0.82f || onScreen.y < 0.12f || onScreen.y > 0.7f)
                {
                    continue;
                }
                if (IsCovered(view.transform.position, ground + Vector3.up * 0.5f))
                {
                    continue;
                }
                found.Add(ground);
            }
        }
        if (found.Count == 0)
        {
            return false;
        }
        spot = found[Random.Range(0, found.Count)];
        return true;
    }

    private void LateUpdate()
    {
        UpdateZombieSight();
        LayoutLabels();
        UpdateBossThreatMarkers();
        UpdateThreatArrows();
    }

    private void UpdateBossThreatMarkers()
    {
        bool fightActive = !IsEndlessMode && boss != null && boss.IsAlive;
        Vector3 playerPosition = PlayerPosition;
        Zombie first = null;
        Zombie second = null;
        float firstTime = 2.5f;
        float secondTime = 2.5f;
        if (fightActive)
        {
            foreach (Zombie zombie in aliveZombies)
            {
                if (zombie.Label == null || !zombie.Label.enabled)
                    continue;

                float estimate = zombie.BossBiteEstimate(playerPosition);
                if (estimate < firstTime)
                {
                    second = first;
                    secondTime = firstTime;
                    first = zombie;
                    firstTime = estimate;
                }
                else if (estimate < secondTime)
                {
                    second = zombie;
                    secondTime = estimate;
                }
            }
        }

        foreach (Zombie zombie in aliveZombies)
            zombie.ShowBossThreat(playerPosition, fightActive, zombie == first || zombie == second);
    }

    // ---- A word only while its zombie can be seen ----
    // A zombie hidden BEHIND something solid (a wall, a building, the stands)
    // has no word on screen and cannot be typed (GetTypingTargets leaves it
    // out) until the camera can see it again. Only the scene counts as cover:
    // other zombies, barrels, crates, bodies, orbs and bombs never hide a word,
    // or a crowd would hide its own back row. Two exceptions keep it fair:
    //   - a zombie OFF SCREEN (to the side, behind) keeps its word at the
    //     screen edge with its red arrow, so one biting from the side can
    //     still be shot;
    //   - the zombie being typed keeps its word, so a half-typed word is never
    //     lost when it steps behind a pillar.
    // It has to stay hidden for HideAfterSeconds before its word goes (no
    // flicker past a thin post); it comes back as soon as it is seen.

    private const float HideAfterSeconds = 0.1f;
    private const float SightEndShort = 0.05f;  // metres: a ray stops just short of the zombie (zombie bodies are skipped anyway, so a wall it hugs still counts)
    private readonly HashSet<Zombie> hiddenZombies = new HashSet<Zombie>();
    private readonly Dictionary<Zombie, float> coveredSince = new Dictionary<Zombie, float>();
    private readonly RaycastHit[] sightHits = new RaycastHit[16];
    private readonly List<Zombie> sightGone = new List<Zombie>();

    private void UpdateZombieSight()
    {
        hiddenZombies.Clear();
        Camera cam = Camera.main;
        if (cam == null)
        {
            return;
        }
        float now = Time.time;
        foreach (Zombie zombie in aliveZombies)
        {
            if (zombie == null || !zombie.HasEmerged || zombie.IsTargeted)
            {
                coveredSince.Remove(zombie);
                continue; // not out yet (left out anyway), or being typed (always kept)
            }
            if (!IsBehindCover(cam, zombie))
            {
                coveredSince.Remove(zombie);
                continue;
            }
            float since;
            if (!coveredSince.TryGetValue(zombie, out since))
            {
                coveredSince[zombie] = now;
                since = now;
            }
            if (now - since >= HideAfterSeconds)
            {
                hiddenZombies.Add(zombie);
                if (zombie.Label != null)
                {
                    zombie.Label.enabled = false; // LayoutLabels only shows the typeable ones
                }
            }
        }

        // Forget zombies that are gone.
        sightGone.Clear();
        foreach (Zombie zombie in coveredSince.Keys)
        {
            if (zombie == null || !zombie.IsAlive)
            {
                sightGone.Add(zombie);
            }
        }
        foreach (Zombie zombie in sightGone)
        {
            coveredSince.Remove(zombie);
        }
    }

    // True if the zombie is on screen but something solid stands between the
    // camera and both its head and its chest. Off screen: false in first
    // person (see above); in THIRD person (CameraDirector.IsThirdPerson, the
    // camera behind the player, who is in the picture with whatever reaches
    // them) a zombie off to the side of the view cannot be seen either, so it
    // is true - but not one behind the player (see below).
    private bool IsBehindCover(Camera cam, Zombie zombie)
    {
        Vector3 head = zombie.HitPoint + Vector3.up * 0.6f;
        Vector3 chest = zombie.HitPoint;
        if (!OnScreen(cam, chest) && !OnScreen(cam, head))
        {
            // Third person: one off to the SIDE of the view is hidden; one BEHIND
            // the player (the rear tunnel) is not: its red arrow shows it, and
            // once close its word is pinned low on the screen (LayoutLabels).
            Vector3 ahead = cam.transform.forward;
            ahead.y = 0f;
            Vector3 toZombie = zombie.Position - player.position;
            toZombie.y = 0f;
            return CameraDirector.IsThirdPerson && Vector3.Dot(ahead, toZombie) > 0f;
        }
        return IsCovered(cam.transform.position, head) && IsCovered(cam.transform.position, chest);
    }

    private static bool OnScreen(Camera cam, Vector3 point)
    {
        Vector3 viewport = cam.WorldToViewportPoint(point);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
    }

    private bool IsCovered(Vector3 from, Vector3 to)
    {
        Vector3 toPoint = to - from;
        float distance = toPoint.magnitude - SightEndShort;
        if (distance <= 0f)
        {
            return false;
        }
        int count = Physics.RaycastNonAlloc(from, toPoint.normalized, sightHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider hit = sightHits[i].collider;
            if (hit == null)
            {
                continue;
            }
            // Only the scene is cover: nothing that moves, dies or gets picked up.
            if (hit.GetComponentInParent<Zombie>() != null || hit.GetComponentInParent<Barrel>() != null
                || hit.GetComponentInParent<SupplyCrate>() != null || hit.GetComponentInParent<Corpse>() != null
                || hit.GetComponentInParent<EnergyOrb>() != null || hit.GetComponentInParent<LureBomb>() != null
                || hit.attachedRigidbody != null || (player != null && hit.transform.IsChildOf(player)))
            {
                continue;
            }
            return true;
        }
        return false;
    }

    // Arrows at the screen edges toward zombies that are off screen.
    private void UpdateThreatArrows()
    {
        bool playing = GameManager.Instance.State == GameState.Playing;
        threatPositions.Clear();
        if (playing)
        {
            foreach (Zombie zombie in aliveZombies)
            {
                threatPositions.Add(zombie.HitPoint);
            }
        }
        hud.UpdateThreatArrows(threatPositions, Camera.main);
    }

    // ---- Enemy words on screen ----
    // Every enemy word is a HUD text (HUD.CreateWordLabel), drawn on top of the
    // 3D scene, so no body can hide it. Every frame each word is pinned to its
    // enemy's LabelAnchor:
    //   - it is hidden while its enemy is behind the camera (except a zombie
    //     within BehindWordDistance: its word is pinned low on its side of the
    //     screen, see BehindPoint);
    //   - if its enemy is off to a side (or above), the word is kept
    //     labelEdgeMargin inside that screen edge, so it can still be read and
    //     typed (KeepOnScreen). For a zombie that is off screen, this puts the
    //     word next to its red threat arrow (only zombies get arrows);
    //   - it shrinks with distance, like the enemy does (labelReferenceDistance),
    //     but is never drawn smaller than minWordFontSize, so it stays readable
    //     even in the map view, where the camera is far above everything;
    //   - it never goes under the HUD along the top of the screen (health,
    //     combo, score): it stays labelTopMargin below the top edge, and
    //     during the boss fight bossLabelTopMargin (below the boss's health bar);
    //   - words are placed one by one in priority order (the word being typed
    //     first, then the nearest enemy first). A word that would overlap one
    //     already placed is pushed up until it is clear, and slides there
    //     smoothly, but never past the top edge: when there is no room left
    //     above, it moves the shortest way to a free spot instead (below or
    //     beside the words in the way).

    [Header("Enemy words")]
    [SerializeField] private float labelReferenceDistance = 12f; // at this distance a word is drawn at full size
    [SerializeField] private float labelMinScale = 0.55f;        // far words never get smaller than this
    [SerializeField] private float labelMaxScale = 1.2f;         // near words never get bigger than this
    [SerializeField] private float labelGap = 4f;                // empty space (HUD units) between stacked words
    [SerializeField] private float labelSlideSharpness = 14f;    // higher = pushed words slide into place faster
    [SerializeField] private float labelEdgeMargin = 110f;       // HUD units: words always stay this far inside the side and bottom edges
    [SerializeField] private float labelTopMargin = 150f;        // HUD units: ...and this far below the top edge (health, combo and score are up there)
    [SerializeField] private float bossLabelTopMargin = 235f;    // HUD units: during the boss fight, below its health bar too
    [SerializeField] private float minWordFontSize = 34f;        // HUD units: no word is ever drawn smaller (34 is about 19 pixels in a 960x600 browser window)
    private const float MapLabelScale = 0.7f;                    // in the map view (waves 2 and 4) words are drawn this much smaller (but never below minWordFontSize)
    private const float LabelSideGap = 30f;                      // HUD units between two words placed side by side (with less, they read as one word)
    private const float LabelSwitchBand = 15f;                   // HUD units: dead band for StackUp (more than the camera's breathing plus one letter's kick)

    private readonly List<ITypingTarget> labelOrder = new List<ITypingTarget>();
    private readonly Dictionary<ITypingTarget, int> labelSeq = new Dictionary<ITypingTarget, int>(); // when each word first appeared
    private int nextLabelSeq;
    private readonly List<Rect> placedLabels = new List<Rect>();

    // How far each word is currently pushed up. A word not in here yet (just
    // spawned) jumps straight to its spot instead of sliding in from elsewhere.
    private Dictionary<TMP_Text, Vector2> labelLifts = new Dictionary<TMP_Text, Vector2>();
    private Dictionary<TMP_Text, Vector2> nextLabelLifts = new Dictionary<TMP_Text, Vector2>();


    // How far below the top edge words must stay right now (lower during the
    // boss fight, when the boss's health bar is up there too).
    private float TopMargin
    {
        get { return boss != null ? Mathf.Max(labelTopMargin, bossLabelTopMargin) : labelTopMargin; }
    }

    private const float BehindWordDistance = 8f;   // metres: a zombie this close keeps its word on screen even behind the camera
    private const float BehindWordHeight = 0.24f;  // ...pinned this high up the screen (above the bottom word box)
    private const float BehindWordSpread = 0.4f;   // ...and up to this far left / right of the middle (fraction of the width)

    private bool IsCloseZombie(ITypingTarget target)
    {
        Zombie zombie = target as Zombie;
        if (zombie == null)
        {
            return false;
        }
        Vector3 offset = zombie.Position - player.position;
        offset.y = 0f;
        return offset.magnitude <= BehindWordDistance;
    }

    // Where to show the word of a close zombie behind the camera: low on the
    // screen, left or right by how far it is to that side (straight behind =
    // the middle), at full size (screen z = 1).
    private static Vector3 BehindPoint(Camera cam, Vector3 worldPoint)
    {
        Vector3 local = cam.transform.InverseTransformPoint(worldPoint);
        float side = Mathf.Clamp(local.x / Mathf.Max(0.5f, Mathf.Abs(local.z)), -1f, 1f);
        Rect view = cam.pixelRect; // the camera's part of the screen (smaller on phones, above the keyboard)
        return new Vector3(view.x + (0.5f + BehindWordSpread * side) * view.width, view.y + BehindWordHeight * view.height, 1f);
    }

    private void LayoutLabels()
    {
        RectTransform layer = hud.WordLayer;
        Camera cam = Camera.main;
        Vector3 cameraPosition = cam.transform.position;

        labelOrder.Clear();
        labelOrder.AddRange(GetTypingTargets());
        labelOrder.RemoveAll(target => target is IScreenWord); // the HUD draws these in their own place
        // A STABLE order: the word being typed first, then every word in the
        // order it first appeared (older ones are usually nearer). Sorting by
        // distance made two words at about the same distance swap places
        // every few frames, and the pile of words shuffled around.
        foreach (ITypingTarget target in labelOrder)
        {
            if (!labelSeq.ContainsKey(target))
            {
                labelSeq[target] = nextLabelSeq++;
            }
        }
        labelOrder.Sort((a, b) =>
        {
            if (a.IsTargeted != b.IsTargeted)
            {
                return a.IsTargeted ? -1 : 1;
            }
            return labelSeq[a].CompareTo(labelSeq[b]);
        });
        if (labelSeq.Count > labelOrder.Count + 32)
        {
            List<ITypingTarget> gone = new List<ITypingTarget>();
            foreach (ITypingTarget known in labelSeq.Keys)
            {
                if (!labelOrder.Contains(known))
                {
                    gone.Add(known);
                }
            }
            foreach (ITypingTarget known in gone)
            {
                labelSeq.Remove(known);
            }
        }

        placedLabels.Clear();
        if (GuidedIntro.TryGetCardBounds(layer, out Rect cardBounds))
            placedLabels.Add(cardBounds);
        int protectedCount = placedLabels.Count;
        Rect labelArea = LabelArea(layer.rect);
        nextLabelLifts.Clear();
        float slide = 1f - Mathf.Exp(-labelSlideSharpness * Time.unscaledDeltaTime);

        foreach (ITypingTarget target in labelOrder)
        {
            TMP_Text label = target.Label;
            RectTransform labelRect = label.rectTransform;

            // Behind the camera: hide the word - unless it is a zombie close to
            // the player (one biting from behind or beside, or about to): its
            // word is pinned low on the screen on its side, next to its red
            // threat arrow, so it can always be read and shot. (Zombies stay
            // and keep biting until killed, so a hidden word would be a trap.)
            Vector3 screenPoint = cam.WorldToScreenPoint(target.LabelAnchor);
            if (screenPoint.z <= 0f)
            {
                if (!target.IsTargeted && !IsCloseZombie(target))
                {
                    label.enabled = false;
                    continue;
                }
                screenPoint = BehindPoint(cam, target.LabelAnchor);
            }

            // Screen pixels -> position inside the word layer (Canvas units).
            Vector2 anchor;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screenPoint, null, out anchor);

            // Size: fit the box to the text, then scale with distance.
            float scale = Mathf.Clamp(labelReferenceDistance / screenPoint.z, labelMinScale, labelMaxScale);
            if (target is Zombie || target is BossPart)
            {
                scale *= Powers.LabelBoost; // enemy words are bigger during a FRENZY
            }
            float mapBlend = CameraDirector.MapBlend;
            scale *= Mathf.Lerp(1f, MapLabelScale, mapBlend); // seen from high up, words are smaller
            scale = Mathf.Max(scale, minWordFontSize / label.fontSize); // ...but never too small to read
            Vector2 textSize = new Vector2(label.preferredWidth, label.preferredHeight);
            // On a narrow view, fit the entire word inside the available area.
            float fitWidth = labelArea.width / Mathf.Max(1f, textSize.x);
            float fitHeight = labelArea.height / Mathf.Max(1f, textSize.y);
            scale = Mathf.Min(scale, Mathf.Min(fitWidth, fitHeight));
            labelRect.sizeDelta = textSize;
            labelRect.localScale = new Vector3(scale, scale, 1f);

            // The word's box on screen with no push, then moved off the words
            // already placed.
            Vector2 size = textSize * scale;
            anchor = KeepOnScreen(anchor, size, labelRect.pivot, layer.rect);
            Rect baseRect = new Rect(anchor - Vector2.Scale(size, labelRect.pivot), size);
            // First person: push the word UP past every word already placed (no
            // room left at the top: to the nearest free spot instead).
            // Map view (seen from above, words crowd together): move it the
            // shortest way, in any direction, to a free spot.
            Rect rect = mapBlend > 0.5f ? SpreadOut(baseRect, layer.rect, LastLift(label)) : StackUp(baseRect, layer.rect, WasMovedAside(label));
            if (OverlapsProtected(rect, protectedCount))
            {
                if (FindFreeSpot(baseRect, layer.rect, out Rect free) || SearchRings(baseRect, labelArea, out free))
                {
                    rect = free;
                }
                else
                {
                    // A crowded view may have no spare slot. Keep the card and
                    // earlier typing targets readable until a slot opens.
                    label.enabled = false;
                    continue;
                }
            }

            // Slide toward the new spot (new words jump straight there).
            Vector2 targetLift = rect.position - baseRect.position;
            Vector2 lift;
            if (labelLifts.TryGetValue(label, out lift))
            {
                lift = Vector2.Lerp(lift, targetLift, slide);
            }
            else
            {
                lift = targetLift;
            }
            Rect visibleRect = new Rect(baseRect.position + lift, size);
            if (target.IsTargeted || !Contains(labelArea, visibleRect) || OverlapsProtected(visibleRect, protectedCount))
            {
                lift = targetLift;
                visibleRect = rect;
            }
            placedLabels.Add(visibleRect);
            if (target.IsTargeted) protectedCount = placedLabels.Count;
            nextLabelLifts[label] = lift;

            labelRect.anchoredPosition = anchor + lift;
            label.enabled = true;

            // The word being typed is drawn on top of all the others.
            if (target.IsTargeted && labelRect.GetSiblingIndex() != layer.childCount - 1)
            {
                labelRect.SetAsLastSibling();
            }
        }

        // Keep only the words that still exist.
        Dictionary<TMP_Text, Vector2> swap = labelLifts;
        labelLifts = nextLabelLifts;
        nextLabelLifts = swap;

        // The dark plates behind the words follow them (same frame: no lag).
        hud.SyncWordPlates();
    }

    // Moves a word that would stick out of the screen back inside it, keeping
    // labelEdgeMargin free at the edges. The word slides straight toward the
    // middle of the screen, so it ends up on the same side as its enemy (for
    // a zombie that is off screen: next to its red threat arrow). A word that
    // already fits does not move.
    //   anchor = where the word's pivot would be (HUD units, 0,0 = screen middle)
    //   size   = the word's size on screen, pivot = the word's pivot, screen = the word layer
    // First person: pushes the word up past every word already placed (it only
    // ever moves up, so this always finishes), but never off the top of the
    // screen. If the pile is too high for that (words piled up high on the
    // screen, like the boss's head word and its energy orbs), it moves the
    // shortest way to a free spot instead (FindFreeSpot). Only when no spot is
    // free does it stop at the top edge, drawn over another word.
    // The top limit stays still while the camera kicks (every letter) and
    // breathes, so a dead band (LabelSwitchBand) keeps the choice steady: a
    // stacked word moves aside only when the pile is clearly too high, and a
    // word moved aside (wasMovedAside) comes back only when there is clearly room.
    private Rect StackUp(Rect rect, Rect screen, bool wasMovedAside)
    {
        Rect pushed = rect;
        bool moved = true;
        while (moved)
        {
            moved = false;
            foreach (Rect placed in placedLabels)
            {
                if (Padded(pushed).Overlaps(placed))
                {
                    pushed.y = placed.yMax + labelGap;
                    moved = true;
                }
            }
        }

        float highest = screen.yMax - TopMargin - pushed.height; // the word's bottom edge when it touches the top limit
        float switchAt = wasMovedAside ? highest - LabelSwitchBand : highest + LabelSwitchBand;
        if (pushed.y > rect.y && pushed.y > switchAt) // it had to be pushed, and the pile is too high
        {
            Rect free;
            if (FindFreeSpot(rect, screen, out free))
            {
                return free;
            }
        }
        pushed.y = Mathf.Min(pushed.y, highest);
        return pushed;
    }

    // True if last frame the word sat below or beside its own spot, so StackUp
    // had moved it to a free spot (a stacked word only ever moves up).
    private bool WasMovedAside(TMP_Text label)
    {
        Vector2 lastLift;
        return labelLifts.TryGetValue(label, out lastLift) && (lastLift.x != 0f || lastLift.y < -1f);
    }

    // Map view: the word already fits -> it stays. Otherwise:
    //   1. where it was moved to last frame, if that spot is still free (so
    //      the words do not jump around while new zombies keep coming);
    //   2. the shortest move next to a word already placed (FindFreeSpot);
    //   3. the nearest free spot further out, searched ring by ring around
    //      where the word wants to be (SearchRings). This is what keeps words
    //      apart in a crowded corner (e.g. the top-right of wave 2), where
    //      the spots next to the other words are all off screen or taken.
    // Only if the whole screen is full does it fall back to stacking it up.
    private Rect SpreadOut(Rect rect, Rect screen, Vector2 lastLift)
    {
        if (!OverlapsPlaced(rect))
        {
            return rect;
        }

        Rect inside = LabelArea(screen);
        if (lastLift.sqrMagnitude > 0.01f)
        {
            Rect kept = new Rect(rect.position + lastLift, rect.size);
            if (Contains(inside, kept) && !OverlapsPlaced(kept))
            {
                return kept;
            }
        }

        Rect free;
        if (FindFreeSpot(rect, screen, out free))
        {
            return free;
        }
        if (SearchRings(rect, inside, out free))
        {
            return free;
        }
        return StackUp(rect, screen, false);
    }

    private const int LabelSearchRings = 10; // how far SearchRings looks: this many word heights / half-widths out

    // Tries spots on growing rings around the word (one word height up / down,
    // half a word width left / right per step) and returns the cheapest free
    // one on the first ring that has any.
    private bool SearchRings(Rect rect, Rect inside, out Rect best)
    {
        best = rect;
        float stepX = rect.width * 0.5f + LabelSideGap;
        float stepY = rect.height + labelGap;
        for (int ring = 1; ring <= LabelSearchRings; ring++)
        {
            float bestCost = float.MaxValue;
            for (int dx = -ring; dx <= ring; dx++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring)
                    {
                        continue; // only the ring itself (the inside was tried already)
                    }
                    Rect spot = new Rect(rect.x + dx * stepX, rect.y + dy * stepY, rect.width, rect.height);
                    if (!Contains(inside, spot) || OverlapsPlaced(spot))
                    {
                        continue;
                    }
                    float cost = Mathf.Abs(dx * stepX) * 1.2f + Mathf.Abs(dy * stepY);
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        best = spot;
                    }
                }
            }
            if (bestCost < float.MaxValue)
            {
                return true;
            }
        }
        return false;
    }

    // Where words may go: the screen minus a small border and the HUD along the top.
    private Rect LabelArea(Rect screen)
    {
        return new Rect(screen.xMin + 10f, screen.yMin + 10f, screen.width - 20f, screen.height - 10f - TopMargin);
    }

    private static bool Contains(Rect outer, Rect inner)
    {
        return inner.xMin >= outer.xMin && inner.xMax <= outer.xMax && inner.yMin >= outer.yMin && inner.yMax <= outer.yMax;
    }

    // How far the word was moved off its own spot last frame (zero if it was not).
    private Vector2 LastLift(TMP_Text label)
    {
        Vector2 lastLift;
        return labelLifts.TryGetValue(label, out lastLift) ? lastLift : Vector2.zero;
    }

    // Tries every spot just above, below, left or right of each word already
    // placed, and gives back the free one (no overlap, on screen) closest to
    // where the word wants to be. Sideways moves count a little more, so words
    // prefer to move up / down. Returns false if no single move frees it.
    private bool FindFreeSpot(Rect rect, Rect screen, out Rect best)
    {
        Rect inside = new Rect(screen.xMin + 10f, screen.yMin + 10f, screen.width - 20f, screen.height - 10f - TopMargin);
        best = rect;
        float bestCost = float.MaxValue;
        foreach (Rect placed in placedLabels)
        {
            TrySpot(new Rect(rect.x, placed.yMax + labelGap, rect.width, rect.height), rect, inside, ref best, ref bestCost);
            TrySpot(new Rect(rect.x, placed.yMin - rect.height - labelGap, rect.width, rect.height), rect, inside, ref best, ref bestCost);
            TrySpot(new Rect(placed.xMin - rect.width - LabelSideGap, rect.y, rect.width, rect.height), rect, inside, ref best, ref bestCost);
            TrySpot(new Rect(placed.xMax + LabelSideGap, rect.y, rect.width, rect.height), rect, inside, ref best, ref bestCost);
        }
        return bestCost < float.MaxValue;
    }

    private void TrySpot(Rect spot, Rect wanted, Rect inside, ref Rect best, ref float bestCost)
    {
        if (spot.xMin < inside.xMin || spot.xMax > inside.xMax || spot.yMin < inside.yMin || spot.yMax > inside.yMax)
        {
            return; // off screen
        }
        if (OverlapsPlaced(spot))
        {
            return;
        }
        Vector2 move = spot.position - wanted.position;
        float cost = Mathf.Abs(move.x) * 1.2f + Mathf.Abs(move.y);
        if (cost < bestCost)
        {
            bestCost = cost;
            best = spot;
        }
    }

    // A word's box with room around it: side by side, two words always keep
    // a clear gap (with none, "love" "faith" read as "lovefaith").
    private static Rect Padded(Rect rect)
    {
        return new Rect(rect.x - LabelSideGap * 0.5f, rect.y, rect.width + LabelSideGap, rect.height);
    }

    private bool OverlapsPlaced(Rect rect)
    {
        foreach (Rect placed in placedLabels)
        {
            if (Padded(rect).Overlaps(placed))
            {
                return true;
            }
        }
        return false;
    }

    private bool OverlapsProtected(Rect rect, int count)
    {
        Rect padded = Padded(rect);
        for (int i = 0; i < count; i++)
        {
            if (padded.Overlaps(placedLabels[i])) return true;
        }
        return false;
    }

    private Vector2 KeepOnScreen(Vector2 anchor, Vector2 size, Vector2 pivot, Rect screen)
    {
        // The middle of the word's box.
        Vector2 middle = anchor + Vector2.Scale(new Vector2(0.5f, 0.5f) - pivot, size);

        // How far from the screen middle the box's middle may be.
        float roomX = Mathf.Max(0f, screen.width * 0.5f - labelEdgeMargin - size.x * 0.5f);
        float roomUp = Mathf.Max(0f, screen.height * 0.5f - TopMargin - size.y * 0.5f);          // above the middle
        float roomDown = Mathf.Max(0f, screen.height * 0.5f - labelEdgeMargin - size.y * 0.5f); // below the middle

        // fit = 1 means it already fits; smaller = pull it that much closer to the middle.
        float fit = 1f;
        if (Mathf.Abs(middle.x) > roomX)
        {
            fit = Mathf.Min(fit, roomX / Mathf.Abs(middle.x));
        }
        if (middle.y > roomUp)
        {
            fit = Mathf.Min(fit, roomUp / middle.y);
        }
        if (middle.y < -roomDown)
        {
            fit = Mathf.Min(fit, roomDown / -middle.y);
        }

        // Pull the box's middle that much closer to the screen middle...
        Vector2 newMiddle = middle * fit;
        // ...and move the word's pivot by the same amount, so the whole box moves together.
        return anchor + (newMiddle - middle);
    }

    // Called by GameManager when the game starts.
    public void BeginWaves()
    {
        if (level == null || level.Encounters.Count == 0)
        {
            return;
        }
        if (endlessMode)
        {
            StartCoroutine(RunEndless());
            return;
        }
        if (EasyTutorial.Active != null)
        {
            CurrentEncounter = level.Encounters[0];
            CurrentWave = 1;
            rail.PlaceAt(CurrentEncounter.StopPosition, CurrentEncounter.Facing);
            StartCoroutine(EasyTutorial.Active.Run(this));
            return;
        }
        resumeIndex = Checkpoint.Has(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) && resumingCheckpoint ? Checkpoint.WaveIndex : 0;
        StartCoroutine(RunLevel());
    }

    private int resumeIndex;          // the wave RunLevel starts at (0 = the first)
    private bool resumingCheckpoint;  // set by GameManager when the run goes on from a checkpoint

    public void ResumeFromCheckpoint()
    {
        resumingCheckpoint = true;
    }

    // Endless mode: stay in one arena and repeat zombie waves forever.
    // No checkpoint, no ride between encounters, and no health-word offers.
    private IEnumerator RunEndless()
    {
        Encounter arena = level.Encounters[0];

        CurrentEncounter = arena;
        CurrentWave = 1;

        // Put the player at the arena's stop and keep them there.
        rail.PlaceAt(arena.StopPosition, arena.Facing);

        // These persist across waves, so new enemy types are introduced only once.
        seenKinds.Clear();
        chainSeen = false;

        // IMPORTANT: fightOn remains false in Endless.
        // UpdateHealthOffer() therefore never offers health regeneration.
        fightOn = false;
        healthOfferedThisWave = false;
        RemoveMedkit();

        GameManager game = GameManager.Instance;

        for (int wave = TestStartWave(); game != null && game.State == GameState.Playing; wave++)
        {
            CurrentWave = wave;
            hud.SetWave(wave, 0);

            // Every endlessBossEveryWaves-th wave is a BOSS fight (stronger each
            // time); wave 15, 25, 35... is THE HYDRA.
            bool hydraWave = wave >= HydraFirstWave && (wave - HydraFirstWave) % HydraEveryWaves == 0;
            bool bossWave = hydraWave || (endlessBossEveryWaves > 0 && wave % endlessBossEveryWaves == 0);
            hud.ShowBanner(hydraWave ? (wave == HydraFirstWave ? "WAVE " + wave + "  -  NEW BOSS: THE HYDRA" : "WAVE " + wave + "  -  THE HYDRA")
                : bossWave ? "WAVE " + wave + "  -  BOSS FIGHT" : "WAVE " + wave);
            if (bossWave)
            {
                Sfx.Play("Boss/boss_intro", 0.04f);
            }
            yield return new WaitForSeconds(BannerSeconds);
            hud.HideBanner();

            yield return UntilNotPaused();
            if (game.State != GameState.Playing)
                yield break;

            // One fresh shield charge per wave.
            game.Powers.OnWaveStart();

            // Existing barrels and energy crates can still be used.
            ActivateProps(arena);
            StartCoroutine(ShowPropHints());

            RunStats stats = game.Stats;
            float fightStart = stats.Seconds;
            int killsAtStart = stats.Kills;
            int correctKeysAtStart = stats.CorrectKeys;
            int wrongKeysAtStart = stats.WrongKeys;
            int healthAtStart = game.Health;

            // Reuse the existing zombie spawning and combat implementation.
            if (hydraWave)
            {
                yield return RunHydraFight(arena, 1 + (wave - HydraFirstWave) / HydraEveryWaves);
            }
            else if (bossWave)
            {
                yield return RunBossFight(arena, wave / endlessBossEveryWaves);
            }
            else
            {
                yield return RunZombieWave(wave, arena);
            }

            yield return UntilNotPaused();
            if (game.State != GameState.Playing)
                yield break;

            // Record the wave's results.
            AnalyticsEvent waveEnd = Analytics.NewEvent("wave_end");
            waveEnd.Add("boss_fight", bossWave);
            waveEnd.Add("wave_number", wave);
            waveEnd.Add("seconds", stats.Seconds - fightStart);
            waveEnd.Add("kills", stats.Kills - killsAtStart);
            waveEnd.Add("correct_keys", stats.CorrectKeys - correctKeysAtStart);
            waveEnd.Add("wrong_keys", stats.WrongKeys - wrongKeysAtStart);
            waveEnd.Add("health_at_start", healthAtStart);
            waveEnd.Add("dda_extra_zombies", bossWave ? 0 : extraZombiesThisWave); // a boss fight has no DDA extras (as in RunLevel)
            Analytics.AddPlayerState(waveEnd);
            Analytics.Send(waveEnd);
            Analytics.FlushSoon();

            // Calibrate adaptive difficulty after the first wave.
            if (DynamicDifficulty.HoldingFirstWave)
            {
                float wpm = DynamicDifficulty.ApplyNow();
                ShowAfterFirstWave(wpm, true);
            }

            DeactivateProps();

            // Reward intermission: the game remains frozen until the player chooses.
            game.BeginEndlessWaveReward(bossWave); // bigger rewards after a boss
            
            while (game != null && game.State == GameState.Reward)
            {
                yield return null;
            }

            yield return UntilNotPaused();
            if (game == null || game.State != GameState.Playing)
            {
                yield break;
            }

            // Short breathing period before the next wave.
            if (endlessWaveBreakSeconds > 0f)
            {
                yield return new WaitForSeconds(endlessWaveBreakSeconds);
            }
            yield return UntilNotPaused(); // (the loop condition above must not see a pause)
        }
    }

    // Waits while the game is paused (Esc, the pause button, the 3-2-1
    // countdown). A wait in RunEndless can end in the very frame the player
    // pauses: without this, its "not Playing" checks would take that pause
    // for the end of the run, and no wave would ever come again.
    private IEnumerator UntilNotPaused()
    {
        GameManager game = GameManager.Instance;
        while (game != null && game.State == GameState.Paused)
        {
            yield return null;
        }
    }

    public IEnumerator RunTutorialFinalWave()
    {
        CurrentWave = 1;
        hud.SetWave(1, 1);
        hud.ShowBanner("WAVE 1 / 1");
        yield return new WaitForSeconds(BannerSeconds);
        hud.HideBanner();
        GameManager game = GameManager.Instance;
        game.Powers.OnWaveStart();
        RunStats stats = game.Stats;
        float start = stats.Seconds;
        int kills = stats.Kills, correct = stats.CorrectKeys, wrong = stats.WrongKeys, health = game.Health;
        yield return RunZombieWave(1, CurrentEncounter);
        if (game.State != GameState.Playing) yield break;
        AnalyticsEvent end = Analytics.NewEvent("wave_end");
        end.Add("boss_fight", false);
        end.Add("seconds", stats.Seconds - start);
        end.Add("kills", stats.Kills - kills);
        end.Add("correct_keys", stats.CorrectKeys - correct);
        end.Add("wrong_keys", stats.WrongKeys - wrong);
        end.Add("health_at_start", health);
        end.Add("dda_extra_zombies", extraZombiesThisWave);
        Analytics.AddPlayerState(end);
        Analytics.Send(end);
        Analytics.FlushSoon();
    }

    // ---- Guided first wave (GuidedIntro) ----

    // A zombie out of the current fight's spawn point number 'point' (doors
    // burst open as usual), at the wave's normal speed. lane: metres to the
    // side, for a group walking side by side. longWord: a long word (FRENZY).
    public Zombie SpawnGuided(int point, ZombieKind kind, float lane = 0f, bool longWord = false)
    {
        List<SpawnPoint> points = CurrentEncounter.SpawnPoints;
        SpawnPoint spawnPoint = points[Mathf.Abs(point) % points.Count];
        if (spawnPoint.Door != null)
        {
            spawnPoint.Door.BurstOpen();
        }
        if (longWord)
        {
            List<char> used = UsedFirstLetters();
            return SpawnZombie(spawnPoint, kind, zombieSpeed, TypingSettings.Style(WordBank.PickWord(used, ZombieKind.Explosive), used));
        }
        return lane == 0f ? SpawnZombie(spawnPoint, kind, zombieSpeed) : SpawnZombieInLane(spawnPoint, kind, zombieSpeed, lane);
    }

    // True when this level's first wave teaches the game (set in Normal only).
    public bool GuidedFirstWave
    {
        get { return guidedFirstWave; }
    }

    public Zombie SpawnTrainingTarget(string word, float distance, float lane, float speed)
    {
        Vector3 forward = CurrentEncounter.Facing;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 at = player.position + forward * distance + right * lane;
        return SpawnZombieAt(at, at, 0f, ZombieKind.Normal, speed, word);
    }

    public void ClearTrainingTargets()
    {
        foreach (Zombie zombie in aliveZombies.ToArray())
            if (zombie != null && zombie.IsAlive) zombie.Despawn();
    }

    // Called by GameManager when the player dies.
    public void StopWaves()
    {
        StopAllCoroutines();
    }

#if UNITY_EDITOR
    // Completes the active zombie wave or boss fight without awarding rewards.
    // The existing wave coroutine handles all subsequent cleanup and progression.
    public bool CompleteCurrentWaveForDebug()
    {
        GameManager game = GameManager.Instance;

        if (!Application.isPlaying
            || game == null
            || game.State != GameState.Playing
            || !CanCompleteCurrentWaveForDebug)
        {
            return false;
        }

        if (debugBossFightActive)
        {
            if (boss == null || !boss.IsAlive)
            {
                return false;
            }
        
            // Boss.Die(false) triggers the normal boss-death cleanup.
            boss.CompleteForDebug();
        }
        else
        {
            // Stop any remaining scheduled zombie spawns.
            debugCompletingWave = true;

            // Remove every currently alive zombie without awarding rewards.
            foreach (Zombie zombie in aliveZombies.ToArray())
            {
                if (zombie != null && zombie.IsAlive)
                {
                    zombie.DespawnForDebug();
                }
            }
        }

        // Projectiles from SPITTERS must not carry into the next wave.
        foreach (EnergyOrb orb in strayOrbs)
        {
            if (orb != null && orb.IsAlive)
            {
                orb.Dissipate();
            }
        }

        strayOrbs.Clear();

        return true;
    }
#endif

    // Called by a zombie when it dies or reaches the player.
    public void RemoveZombie(Zombie zombie)
    {
        aliveZombies.Remove(zombie);
    }

    // Called by a SPITTER: its acid glob can be typed like any target.
    public void AddStrayOrb(EnergyOrb orb)
    {
        strayOrbs.Add(orb);
    }

    // True while an acid glob or a SNIPER's bullet is still in the air. The
    // wave waits for it (it is typed, hits, or is blocked by the shield), so it
    // cannot hit the player after WAVE CLEARED, on the ride or after a reward.
    private bool StrayOrbsInFlight()
    {
        foreach (EnergyOrb orb in strayOrbs)
        {
            if (orb != null && orb.IsAlive)
            {
                return true;
            }
        }
        return false;
    }

    // True while an explosion is still going off. A red zombie caught in a
    // blast explodes 0.15 s later, and the whole chain scores its kills (and
    // energy) only when its last blast is done. Without this wait the wave's
    // "wave_end" kills and the checkpoint would miss a chain that clears the
    // wave. An Explosion removes itself about half a second after its blast.
    private static bool ExplosionsGoingOff()
    {
        return Object.FindFirstObjectByType<Explosion>() != null;
    }

    // Called by a SPLITTER shot dead at 'at': its word (splitterWord) broke
    // into two halves. Two SPLITLINGS appear on its left and right (as seen by
    // the player), each carrying a new word that HIDES one half ("SUN" ->
    // "SUNSHINE", "SET" -> "UPSET"), and run at the player.
    public void SpawnSplitlings(Vector3 at, float speed, string splitterWord, string firstHalf, string secondHalf)
    {
        Vector3 toPlayer = player.position - at;
        toPlayer.y = 0f;
        Vector3 side = toPlayer.sqrMagnitude > 0.001f ? new Vector3(toPlayer.z, 0f, -toPlayer.x).normalized : Vector3.right;
        string[] halves = { firstHalf, secondHalf };
        for (int i = 0; i < 2; i++)
        {
            Vector3 spot = at + side * (i == 0 ? -1f : 1f);
            string word = WordBank.PickWordContaining(halves[i], splitterWord, UsedFirstLetters());
            Zombie splitling = SpawnZombieAt(spot, spot, 0f, ZombieKind.Splitling, speed, word);
            splitling.MarkFragment(halves[i]);
        }
    }

    // A coroutine: it runs over many frames. Every "yield return" pauses it here
    // and Unity continues it later (after the wait is over, or on the next frame).
    private IEnumerator RunLevel()
    {
        // Normal: the HUD starts empty and wave 1 teaches the game (unless skipped).
        // Back from a CHECKPOINT: start at the saved wave, standing where the
        // wave before it was fought, with the earlier gates already open.
        int first = resumeIndex;
        resumeIndex = 0;
        seenKinds.Clear();
        chainSeen = false;
        if (first > 0)
        {
            Encounter before = level.Encounters[first - 1];
            rail.PlaceAt(before.StopPosition, before.Facing);
            for (int i = 0; i < first; i++)
            {
                if (level.Encounters[i].ExitGate != null)
                {
                    level.Encounters[i].ExitGate.OpenAtOnce();
                }
            }
            seenKinds.UnionWith(Checkpoint.SeenKinds);
            chainSeen = Checkpoint.ChainSeen;
            hud.ShowHint("Back at the checkpoint: Wave " + (first + 1), 3f);
        }
        else if (guidedFirstWave)
        {
            GuidedIntro.Begin(this, hud);
        }
        int count = level.Encounters.Count;

        for (int index = first; index < count; index++)
        {
            Encounter encounter = level.Encounters[index];
            int wave = index + 1;
            CurrentEncounter = encounter;
            CurrentWave = wave;
            hud.SetWave(wave, count);

            // 1. Ride to the fight. On a long run, a few zombies jump into the
            //    road (not before the first fight: the player has not been
            //    shown how to type yet).
            rail.RideAlong(encounter.Route, encounter.Facing);
            RunStats stats = GameManager.Instance.Stats;
            float rideStart = stats.Seconds;
            int healthAtRideStart = GameManager.Instance.Health;
            ambushersPlaced = 0;
            ambushersWoken = 0;
            AnalyticsEvent rideStartEvent = Analytics.NewEvent("ride_start");
            rideStartEvent.Add("boss_next", encounter.IsBossFight);
            Analytics.Send(rideStartEvent);

            Coroutine ambush = index > 0 && EasyTutorial.Active == null ? StartCoroutine(RideAmbush(wave, encounter.IsBossFight)) : null;
            while (!rail.IsStopped)
            {
                yield return null;
            }
            if (ambush != null)
            {
                StopCoroutine(ambush);
            }
            ClearAmbush();

            AnalyticsEvent rideEnd = Analytics.NewEvent("ride_end");
            rideEnd.Add("seconds", stats.Seconds - rideStart);
            rideEnd.Add("ambushers_placed", ambushersPlaced);
            rideEnd.Add("ambushers_woken", ambushersWoken);  // the ones the player got to see
            rideEnd.Add("health_at_start", healthAtRideStart);
            Analytics.AddPlayerState(rideEnd);
            Analytics.Send(rideEnd);

            // 2. Fight.
            hud.ShowBanner(encounter.IsBossFight ? "BOSS FIGHT" : "Wave " + wave);
            if (encounter.IsBossFight)
            {
                Sfx.Play("Boss/boss_intro", 0.04f);
            }
            yield return new WaitForSeconds(BannerSeconds);
            hud.HideBanner();
            GameManager.Instance.Powers.OnWaveStart(); // a new combo weapon can be bought
            // The guided first wave wakes each barrel / box only when it teaches
            // it (fewer words on screen, and a blast cannot use them up early).
            if (!(wave == 1 && GuidedIntro.Running))
            {
                ActivateProps(encounter);
            }
            StartCoroutine(ShowPropHints());
            fightOn = true;
            healthOfferedThisWave = false;

            float fightStart = stats.Seconds;
            int killsAtStart = stats.Kills;
            int correctKeysAtStart = stats.CorrectKeys;
            int wrongKeysAtStart = stats.WrongKeys;
            int healthAtStart = GameManager.Instance.Health;

            if (encounter.IsBossFight)
            {
                yield return RunBossFight(encounter);
            }
            else if (wave == 1 && GuidedIntro.Running)
            {
                LogGuidedWaveStart();
                yield return GuidedIntro.RunGuidedWave(); // Normal: wave 1 teaches the game, one thing at a time
            }
            else
            {
                yield return RunZombieWave(wave, encounter);
            }

            // Analytics: the fight is won (a death ends the run instead, see "run_end").
            AnalyticsEvent waveEnd = Analytics.NewEvent("wave_end");
            waveEnd.Add("boss_fight", encounter.IsBossFight);
            waveEnd.Add("seconds", stats.Seconds - fightStart);
            waveEnd.Add("kills", stats.Kills - killsAtStart);
            waveEnd.Add("correct_keys", stats.CorrectKeys - correctKeysAtStart);
            waveEnd.Add("wrong_keys", stats.WrongKeys - wrongKeysAtStart);
            waveEnd.Add("health_at_start", healthAtStart);
            waveEnd.Add("dda_extra_zombies", encounter.IsBossFight ? 0 : extraZombiesThisWave); // on top of "zombies_planned" (wave_start)
            Analytics.AddPlayerState(waveEnd);
            Analytics.Send(waveEnd);
            Analytics.FlushSoon();

            // ADAPTIVE DIFFICULTY: wave 1 was the measurement; from now on the
            // zombies follow the player's speed (said on the ride to wave 2).
            if (DynamicDifficulty.HoldingFirstWave)
            {
                float wpm = DynamicDifficulty.ApplyNow();
                ShowAfterFirstWave(wpm, index + 1 < count);
            }

            // CHECKPOINT: a death from here on starts again at the next wave.
            if (index + 1 < count)
            {
                Checkpoint.Save(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, index + 1,
                    GameManager.Instance.Score, GameManager.Instance.SkillEnergy, seenKinds, chainSeen);
            }

            // 3. Cleared: the next gate opens.
            fightOn = false;
            DeactivateProps(); // an unused medkit goes too
            if (encounter.ExitGate != null)
            {
                encounter.ExitGate.Open();
                yield return new WaitForSeconds(GateSeconds);
            }
        }

        GameManager.Instance.WinGame();
    }

    // The message on the ride after wave 1: the measured speed (when the
    // adaptive difficulty is on) and, where the level teaches the game
    // (guidedFirstWave), that there is more to discover.
    private void ShowAfterFirstWave(float wpm, bool moreWaves)
    {
        if (!moreWaves)
        {
            return;
        }
        string speed = wpm > 200f ? "200+" : Mathf.RoundToInt(wpm).ToString(); // a few lightning-fast words can read absurdly high
        string text = DynamicDifficulty.Enabled ? "Tuned to your speed: " + speed + " WPM" : "";
        if (guidedFirstWave)
        {
            text += (text.Length > 0 ? "\n" : "") + "Keep playing to discover new kinds of zombies";
        }
        if (text.Length > 0)
        {
            hud.ShowHint(text, 6f);
        }
    }

    // ---- Ambush on the run ----
    // A long run between two fights is not just a ride: a few zombies are
    // waiting along the road. They NEVER pop up in view:
    //   - they are all placed when the run starts, each on the route (so never
    //     inside a wall) at a spot the camera cannot see at that moment (off
    //     screen, or hidden behind a building; if the planned spot can be seen,
    //     the next hidden spot further along the road is used);
    //   - a placed zombie LURKS (Zombie.IsLurking): it stands still, has no word
    //     and cannot be typed. The moment the player sees it, it wakes up: it
    //     gets a short word and walks at the player, so a zombie waiting round
    //     a corner steps out from behind the building.
    // While a woken one is in the road ahead (within AmbushSlowDistance), the
    // run slows to AmbushRideSpeed so there is time to type its word. Shoot it
    // and the run goes on at full speed; miss it and it bites once. One the
    // player rides past disappears quietly (no score, no bite).

    private const float AmbushRideSpeed = 3.8f;   // metres per second while a woken ambush zombie is in the road ahead
    private const float AmbushSlowDistance = 35f; // ...within this many metres
    private const float AmbushStartGap = 30f;     // the first one waits at least this far along the run
    private const float AmbushEndGap = 12f;       // none closer than this to the stop (the fight is about to start)
    [Header("Ambush on the run")]
    [SerializeField] private float ambushSpacing = 30f;   // metres of run per ambush zombie
    [SerializeField] private float ambushMinApart = 18f;  // metres between two of them along the road
    [SerializeField] private int ambushMax = 3;
    // NORMAL: the two ambushers on the run INTO THE BOSS FIGHT are special:
    // the first a RUNNER (yellow, fast), the second a SPITTER (it stops and
    // spits acid globs whose words must be typed too). Off = plain ones.
    [SerializeField] private bool bossRunSpecials = false;
    private const float AmbushWakeGap = 2.5f;   // seconds between two ambushers waking
    private const float AmbushSearchStep = 2f;    // looking for a hidden spot: try every 2 m further along

    private readonly List<Zombie> ambushers = new List<Zombie>();
    private int ambushersPlaced;  // this run between two fights (for analytics)
    private int ambushersWoken;
    private readonly Dictionary<Zombie, float> ambushAlong = new Dictionary<Zombie, float>(); // where each one waits: metres along the run (RailMover.Travelled)
    private const float AmbushPassedBy = 1.5f;   // ridden this far past where it waited: it is behind the player, it goes

    private IEnumerator RideAmbush(int wave, bool bossNext)
    {
        yield return null; // the run has just been set up: let it start
        float runLength = rail.RemainingDistance;
        float speed = zombieSpeed + zombieSpeedPerWave * (wave - 1);

        // 1. Place them now, before the camera can see them: evenly along the
        //    run, each moved further along until the camera cannot see it.
        int count = Mathf.Clamp(Mathf.FloorToInt((runLength - AmbushStartGap - AmbushEndGap) / ambushSpacing) + 1, 0, ambushMax);
        float lastPlaced = -ambushMinApart;
        for (int i = 0; i < count; i++)
        {
            float planned = Mathf.Lerp(AmbushStartGap, runLength - AmbushEndGap, count == 1 ? 0.5f : (float)i / (count - 1));
            float along = Mathf.Max(planned, lastPlaced + ambushMinApart);
            while (along <= runLength - AmbushEndGap && CanBeSeen(AmbushSpot(along, i)))
            {
                along += AmbushSearchStep;
            }
            if (along > runLength - AmbushEndGap)
            {
                continue; // no hidden spot left on this run
            }
            ZombieKind kind = !bossRunSpecials || !bossNext ? ZombieKind.Normal
                : i == 0 ? ZombieKind.Runner : i == 1 ? ZombieKind.Spitter : ZombieKind.Normal;
            PlaceAmbusher(AmbushSpot(along, i), speed, rail.Travelled + along, kind);
            lastPlaced = along;
        }

        float nextWake = 0f;

        // 2. While riding: wake the ones the player can see, drop the ones
        //    ridden past, and slow down while a woken one is in the road ahead.
        while (rail.IsRiding)
        {
            bool slow = false;
            for (int i = ambushers.Count - 1; i >= 0; i--)
            {
                Zombie zombie = ambushers[i];
                if (zombie == null || !zombie.IsAlive)
                {
                    ambushers.RemoveAt(i);
                    continue;
                }
                Vector3 fromPlayer = zombie.Position - player.position;
                fromPlayer.y = 0f;
                // Ridden past: measured along the road (not by the way the player
                // faces, which swings round in a corner).
                if (rail.Travelled > ambushAlong[zombie] + AmbushPassedBy)
                {
                    zombie.Despawn(); // ridden past
                    ambushers.RemoveAt(i);
                    continue;
                }
                if (zombie.IsLurking && Time.time >= nextWake && CanBeSeen(zombie.Position))
                {
                    WakeAmbusher(zombie);
                    // nextWake = Time.time + AmbushWakeGap;
                }
                if (!zombie.IsLurking && fromPlayer.magnitude < AmbushSlowDistance && Vector3.Dot(fromPlayer, rail.Heading) > 0f)
                {
                    slow = true;
                }
            }
            rail.RideFocus = RideFocusZombie();
            rail.SpeedCap = slow ? AmbushRideSpeed : float.MaxValue;
            yield return null;
        }
        rail.RideFocus = null;
    }

    // The woken ambush zombie the player should face while riding: the one
    // whose word is being typed, or else the nearest one within
    // AmbushSlowDistance (null = none: look along the road).
    private Vector3? RideFocusZombie()
    {
        ITypingTarget typed = GameManager.Instance.Typing != null ? GameManager.Instance.Typing.CurrentTarget : null;
        Zombie best = null;
        float bestDistance = AmbushSlowDistance;
        foreach (Zombie zombie in ambushers)
        {
            if (zombie == null || !zombie.IsAlive || zombie.IsLurking)
            {
                continue;
            }
            if (ReferenceEquals(typed, zombie))
            {
                return zombie.Position;
            }
            Vector3 fromPlayer = zombie.Position - player.position;
            fromPlayer.y = 0f;
            if (fromPlayer.magnitude < bestDistance)
            {
                bestDistance = fromPlayer.magnitude;
                best = zombie;
            }
        }
        return best != null ? best.Position : (Vector3?)null;
    }

    // A spot 'along' metres along the run from where it started (the run has
    // only just begun), a little to the left or right of the middle of the road.
    private Vector3 AmbushSpot(float along, int number)
    {
        Vector3 at = rail.PointAhead(along);
        Vector3 ahead = rail.PointAhead(along + 0.5f) - at;
        ahead.y = 0f;
        if (ahead.sqrMagnitude < 0.0001f)
        {
            ahead = rail.Heading;
        }
        ahead.Normalize();
        Vector3 side = new Vector3(ahead.z, 0f, -ahead.x) * (number % 2 == 0 ? 0.8f : -0.8f);
        return at + side;
    }

    // Can the camera see a zombie standing here? On screen (with a small margin)
    // and nothing solid (a building) between the camera and its head or chest.
    private static bool CanBeSeen(Vector3 groundPoint)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            return true; // cannot tell: treat as seen (never spawn blindly)
        }
        return CanSee(cam, groundPoint + Vector3.up * 1.9f) || CanSee(cam, groundPoint + Vector3.up * 1.0f);
    }

    private static bool CanSee(Camera cam, Vector3 point)
    {
        Vector3 viewport = cam.WorldToViewportPoint(point);
        if (viewport.z <= 0f || viewport.x < -0.05f || viewport.x > 1.05f || viewport.y < -0.05f || viewport.y > 1.05f)
        {
            return false; // behind the camera or off screen
        }
        Vector3 from = cam.transform.position;
        Vector3 toPoint = point - from;
        float distance = toPoint.magnitude;
        if (distance < 0.8f)
        {
            return true;
        }
        // Stop a little short, so the zombie's own body does not count as "in the way".
        return !Physics.Raycast(from, toPoint / distance, distance - 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    // A lurking zombie: in the scene, but not yet one of the zombies that can be
    // typed, hit or seen on the HUD (it is out of the alive list until it wakes).
    private void PlaceAmbusher(Vector3 at, float speed, float along, ZombieKind kind = ZombieKind.Normal)
    {
        Zombie zombie = SpawnZombieAt(at, at, 0.2f, kind, speed, "AMBUSH");
        if (zombie == null)
        {
            return;
        }
        aliveZombies.Remove(zombie);
        zombie.StartLurking();
        ambushers.Add(zombie);
        ambushAlong[zombie] = along;
        ambushersPlaced += 1;
    }

    // The player sees it: it gets a short word (quick to type on the move) and
    // joins the alive zombies (word on screen, typeable, red arrow, blasts...).
    private void WakeAmbusher(Zombie zombie)
    {
        zombie.Wake(WordBank.PickWord(UsedFirstLetters(), ZombieKind.Runner));
        aliveZombies.Add(zombie);
        ambushersWoken += 1;
        if (Powers.IsFrenzy)
        {
            zombie.EnterFrenzy(WordBank.PickFrenzyWord(UsedFirstLetters())); // nothing happens if it already has a frenzy word
        }
        Tutorial.Once("ambush", "AMBUSH: shoot the zombie in the road.", 4f);
    }

    // Called by GameManager when the run ends during a ride: the ambush
    // zombies still lurking (they are not in AliveZombies) get their
    // "zombie" analytics event too (woken ones are in AliveZombies already).
    public void LogLurkersRunOver()
    {
        foreach (Zombie zombie in ambushers)
        {
            if (zombie != null && zombie.IsAlive && zombie.IsLurking)
            {
                zombie.LogRunOver();
            }
        }
    }

    // The run is over and the speed limit is lifted. A woken ambush zombie
    // still coming stays and joins the fight (taking it away in plain view
    // would look like it vanished); one still lurking was never seen, so it
    // quietly goes.
    private void ClearAmbush()
    {
        foreach (Zombie zombie in ambushers)
        {
            if (zombie != null && zombie.IsLurking)
            {
                zombie.Despawn();
            }
        }
        ambushers.Clear();
        ambushAlong.Clear();
        rail.SpeedCap = float.MaxValue;
    }

    // ---- A zombie wave ----

    private int extraZombiesThisWave; // ADAPTIVE DIFFICULTY's extra zombies in the wave being fought (analytics, "wave_end")

    private IEnumerator RunZombieWave(int wave, Encounter encounter)
    {
    #if UNITY_EDITOR
        currentWaveActive = true;
        debugCompletingWave = false;
        debugBossFightActive = false;
    #endif
        extraZombiesThisWave = 0;
        spreadApproach = true; // this wave's zombies come in on curves to spots of their own (AssignApproach)
        int difficultyWave = endlessMode ? Mathf.Min(wave, endlessDifficultyCapWave) : wave;
        // 1. This wave's numbers. Wave 1 uses the base values.
        // ADAPTIVE DIFFICULTY: slower typists get a smaller wave (never under 3);
        // faster ones get extra zombies at the end instead (ExtraZombies, below).
        int zombiesThisWave = Mathf.Max(3, Mathf.RoundToInt((zombiesBase + zombiesPerWave * difficultyWave) * DynamicDifficulty.DensityFactor));
        if (endlessMode)
        {
            zombiesThisWave = Mathf.Min(zombiesThisWave, Mathf.Max(3, endlessMaxBaseZombiesPerWave));
        }
        float speed = zombieSpeed + zombieSpeedPerWave * (difficultyWave - 1);
        if (endlessMode)
        {
            speed = Mathf.Min(speed, endlessMaxZombieSpeed);
        }
        float interval = spawnInterval - spawnIntervalPerWave * (difficultyWave - 1);
        if (interval < MinSpawnInterval)
        {
            interval = MinSpawnInterval;
        }

        // The WORD CHAIN pairs come on top of the wave's zombies (2 more each).
        HashSet<int> pairStarts;
        ZombieKind[] plan = AddChainPairs(PlanKinds(zombiesThisWave, difficultyWave), difficultyWave, out pairStarts);
        zombiesThisWave = plan.Length;
        Tutorial.Once("type", "Type the word above a zombie to shoot it.", 5f);
        LogWaveStart(plan, pairStarts.Count, speed, interval, encounter); // the level's own numbers (the "dda_" fields say how they were scaled)

        // 1b. Kinds the player has never met come first, ONE AT A TIME: one
        //     zombie of the new kind on its own (with its one-line hint), and
        //     the next only once it is dead. Then the wave as planned.
        yield return IntroduceNewKinds(plan, pairStarts.Count > 0, encounter, speed);
        int snipers = SnipersFor(wave); // Endless: SNIPERS on the stands, during the wave
        int snipersOut = 0;
        int rearRush = RearRushFor(wave); // Endless: a pack from the tunnel behind the player, half way through
        bool rearDone = rearRush == 0;
        rearPending = 0;

        // 2. Zombies come out in packs of GroupSize, from the spawn points in turn
        //    (a shuffled order, so it is not the same door every time).
        List<SpawnPoint> order = new List<SpawnPoint>(encounter.SpawnPoints);
        if (order.Count == 0)
        {
            Debug.LogError("WaveSpawner: the fight \"" + encounter.name + "\" has no spawn points under it.");
            #if UNITY_EDITOR
            currentWaveActive = false;
            debugCompletingWave = false;
            #endif
            spreadApproach = false;
            yield break;
        }
        Shuffle(order);
        int spawned = 0;
        int next = 0;
        while (spawned < zombiesThisWave)
        {
        #if UNITY_EDITOR
            if (debugCompletingWave) break;
        #endif

            // Never too many at once: wait until some are shot.
            while (GroundZombieCount() >= MaxOnScreen)
            {
        #if UNITY_EDITOR
                if (debugCompletingWave) break;
        #endif
                yield return null;
            }

        #if UNITY_EDITOR
            if (debugCompletingWave) break;
        #endif
            // (These two must stay OUTSIDE the #if above: inside it they only ran
            // in the Editor, and the WebGL build sent every sniper and the rear
            // rush at once after the last front zombie.)
            snipersOut = SpawnDueSnipers(wave, encounter, snipers, snipersOut, spawned, zombiesThisWave, false);
            if (!rearDone && spawned * 2 >= zombiesThisWave)
            {
                rearDone = true;
                StartCoroutine(RearRush(rearRush, speed));
            }
            SpawnPoint point = order[next % order.Count];
            next += 1;

            // ADAPTIVE DIFFICULTY: a fast typist gets one more zombie per pack.
            int pack = Mathf.Min(Mathf.Max(1, encounter.GroupSize) + DynamicDifficulty.PackBonus, zombiesThisWave - spawned);
            if (point.Door != null)
            {
                point.Door.BurstOpen();
            }

            // A pack of 3 or more does not all come out of one door: its last
            // zombie comes from a door on the OTHER side of the player's view
            // (so a pack from the right sends one from the left, and back).
            SpawnPoint otherSide = pack >= 3 ? OtherSidePoint(point, order, encounter) : null;

            int packLeft = pack;
            int member = 0;
            while (packLeft > 0 && spawned < zombiesThisWave)
            {
            #if UNITY_EDITOR
                if (debugCompletingWave) break;
            #endif
                // A WORD CHAIN pair takes two places of the plan and comes out together.
                if (pairStarts.Contains(spawned) && SpawnChainPair(point, order, speed))
                {
                    spawned += 2;
                    packLeft -= 2;
                }
                else
                {
                    bool last = packLeft == 1;
                    if (last && otherSide != null)
                    {
                        if (otherSide.Door != null)
                        {
                            otherSide.Door.BurstOpen();
                        }
                        SpawnZombie(otherSide, plan[spawned], speed);
                    }
                    else
                    {
                        // Side by side, not in one spot: each member of the pack
                        // gets its own lane across the doorway.
                        int atThisDoor = otherSide != null ? pack - 1 : pack;
                        float lane = (member - (atThisDoor - 1) * 0.5f) * PackLaneWidth;
                        SpawnZombieInLane(point, plan[spawned], speed, lane);
                    }
                    spawned += 1;
                    packLeft -= 1;
                }
                member += 1;
                if (packLeft > 0)
                {
                    yield return new WaitForSeconds(PackStagger);
                }
            }
            // ADAPTIVE DIFFICULTY: read at every pack, so a wave already under
            // way follows the player's measured speed too.
        #if UNITY_EDITOR
            if (!debugCompletingWave)
        #endif
            {
                yield return new WaitForSeconds(interval * pack * DynamicDifficulty.SpawnIntervalFactor);
            }
        }

        // 2b. ADAPTIVE DIFFICULTY: a fast typist gets extra zombies at the end
        //     of the wave (normal ones, and runners once runners have come),
        //     a little quicker than the packs. None at or below the reference speed.
        int extra = DynamicDifficulty.ExtraZombies(zombiesThisWave);
        extraZombiesThisWave = extra;
        for (int i = 0; i < extra; i++)
        {
        #if UNITY_EDITOR
            if (debugCompletingWave) break;
        #endif
            while (GroundZombieCount() >= MaxOnScreen)
            {
            #if UNITY_EDITOR
                if (debugCompletingWave) break;
            #endif
                yield return null;
            }
            #if UNITY_EDITOR
            if (debugCompletingWave) break;
            #endif
            SpawnPoint point = order[next % order.Count];
            next += 1;
            if (point.Door != null)
            {
                point.Door.BurstOpen();
            }
            ZombieKind kind = difficultyWave >= runnerFirstWave && i % 3 == 2 ? ZombieKind.Runner : ZombieKind.Normal;
            SpawnZombie(point, kind, speed);
            yield return new WaitForSeconds(interval * 0.6f * DynamicDifficulty.SpawnIntervalFactor);
        }

        snipersOut = SpawnDueSnipers(wave, encounter, snipers, snipersOut, spawned, zombiesThisWave, true); // any still to come
        if (!rearDone)
        {
            rearDone = true;
            StartCoroutine(RearRush(rearRush, speed));
        }

        // 3. Wait until every zombie of this wave is dead or removed, its globs
        //    and bullets are gone too, and a last chain reaction has scored.
        while (aliveZombies.Count > 0 || rearPending > 0 || StrayOrbsInFlight() || ExplosionsGoingOff())
        {
            yield return null;
        }
        spreadApproach = false;
        #if UNITY_EDITOR
        currentWaveActive = false;
        debugCompletingWave = false;
        #endif
    }



    // ---- REAR RUSH (Endless) ----
    // The arena has a tunnel BEHIND the player (a SpawnPoint whose name starts
    // with "Rear", NOT under the fight, so the normal packs never use it). From
    // rearFirstWave on, every rearEveryWaves waves a small pack comes out of it
    // once the wave is half out: "BEHIND YOU!", then 2 zombies (one more every
    // 6 waves, at most rearMax; one fewer for a slow typist, never under 1),
    // on top of the wave's own. They are shown by the red threat arrows and,
    // once close, by their words pinned low on the screen (LayoutLabels).
    private const string RearPrefix = "Rear";
    private SpawnPoint rearPoint;
    private bool rearSearched;
    private int rearPending; // rush zombies still to come out (the wave is not over until they are out and dead)
    private bool spawningRear; // true while a rush zombie is being made: it charges straight at the player (no fan, see AssignApproach)
    private const float RearSpeedFactor = 1.25f; // rush zombies are a little faster: they have a long way to come

    private int RearRushFor(int wave)
    {
        if (!endlessMode || wave < rearFirstWave || rearMax <= 0 || (wave - rearFirstWave) % Mathf.Max(1, rearEveryWaves) != 0)
        {
            return 0;
        }
        if (!rearSearched)
        {
            rearSearched = true;
            foreach (SpawnPoint point in FindObjectsByType<SpawnPoint>(FindObjectsSortMode.None))
            {
                if (point.name.StartsWith(RearPrefix) && point.GetComponentInParent<Encounter>() == null)
                {
                    rearPoint = point;
                    break;
                }
            }
        }
        if (rearPoint == null)
        {
            return 0;
        }
        int count = 2 + (wave - rearFirstWave) / 6;
        if (DynamicDifficulty.DensityFactor < 0.8f)
        {
            count -= 1;
        }
        return Mathf.Clamp(count, 1, rearMax);
    }

    private IEnumerator RearRush(int count, float speed)
    {
    #if UNITY_EDITOR
        if (debugCompletingWave)
        {
            yield break; // the debug "complete this wave" skips it
        }
    #endif
        rearPending += count;
        hud.ShowHint("BEHIND YOU!", 2.5f);
        if (rearPoint.Door != null)
        {
            rearPoint.Door.BurstOpen();
        }
        for (int i = 0; i < count; i++)
        {
            GameManager game = GameManager.Instance;
            if (game == null || game.State == GameState.Lost)
            {
                break;
            }
            float lane = (i - (count - 1) * 0.5f) * PackLaneWidth;
            spawningRear = true;
            SpawnZombieInLane(rearPoint, i == count - 1 && count >= 3 ? ZombieKind.Runner : ZombieKind.Normal, speed * RearSpeedFactor, lane);
            spawningRear = false;
            rearPending -= 1;
            if (i < count - 1)
            {
                yield return new WaitForSeconds(PackStagger);
            }
        }
        rearPending = 0;
    }

    // ---- SNIPERS (Endless) ----
    // From sniperFirstWave on, an Endless wave has SNIPERS: zombies that stand
    // on a perch in the stands (an empty object named "Sniper Perch ..." under
    // the arena's fight, made by Tools/CreateEndlessScene.ps1) and shoot
    // bullets with words (Zombie, SNIPER). How many:
    //   1 in its first wave, one more every sniperEveryWaves waves, at most
    //   sniperMax (and never more than there are perches);
    //   ADAPTIVE DIFFICULTY: one more for a fast typist (PackBonus), one fewer
    //   (never under 1) for a slow one (DensityFactor < 0.8).
    // They come during the wave, spread over it (the k-th of n once k/(n+1)
    // of the wave's zombies are out), never two on one perch. They do not
    // take a place under MaxOnScreen, but the wave only ends when they are dead.
    // Their pace: the time between shots shrinks from 7 s by 0.2 s a wave (to
    // 3.5 s), a bullet's flight from 4.5 s by 0.08 s a wave (to 2.5 s); a
    // slower typist gets more time between shots (SpawnIntervalFactor).
    private const string SniperPerchPrefix = "Sniper Perch";
    private readonly List<Transform> sniperPerches = new List<Transform>();
    private Encounter perchesOf;

    private int SnipersFor(int wave)
    {
        if (!endlessMode || wave < sniperFirstWave || sniperMax <= 0)
        {
            return 0;
        }
        int count = 1 + (wave - sniperFirstWave) / Mathf.Max(1, sniperEveryWaves);
        count += DynamicDifficulty.PackBonus;
        if (DynamicDifficulty.DensityFactor < 0.8f)
        {
            count -= 1;
        }
        return Mathf.Clamp(count, 1, sniperMax);
    }

    // Zombies that walk (snipers stand on the stands and leave room for them).
    private int GroundZombieCount()
    {
        int count = 0;
        foreach (Zombie zombie in aliveZombies)
        {
            if (zombie != null && zombie.Kind != ZombieKind.Sniper)
            {
                count++;
            }
        }
        return count;
    }

    // Spawns every sniper whose moment has come (see above). Returns how many are out now.
    private int SpawnDueSnipers(int wave, Encounter encounter, int snipers, int snipersOut, int spawned, int total, bool all)
    {
    #if UNITY_EDITOR
        if (debugCompletingWave)
        {
            return snipers; // the debug "complete this wave" skips them
        }
    #endif
        while (snipersOut < snipers && (all || spawned * (snipers + 1) >= total * (snipersOut + 1)))
        {
            if (!SpawnSniper(wave, encounter))
            {
                return snipers; // no free perch: no more this wave
            }
            snipersOut++;
        }
        return snipersOut;
    }

    private bool SpawnSniper(int wave, Encounter encounter)
    {
        if (perchesOf != encounter)
        {
            perchesOf = encounter;
            sniperPerches.Clear();
            foreach (Transform child in encounter.GetComponentsInChildren<Transform>())
            {
                if (child.name.StartsWith(SniperPerchPrefix))
                {
                    sniperPerches.Add(child);
                }
            }
        }
        List<Transform> free = new List<Transform>();
        foreach (Transform perch in sniperPerches)
        {
            bool taken = false;
            foreach (Zombie zombie in aliveZombies)
            {
                if (zombie != null && zombie.Kind == ZombieKind.Sniper && Vector3.Distance(zombie.transform.position, perch.position) < 1f)
                {
                    taken = true;
                    break;
                }
            }
            if (!taken)
            {
                free.Add(perch);
            }
        }
        if (free.Count == 0)
        {
            return false;
        }
        Transform spot = free[Random.Range(0, free.Count)];
        Zombie sniper = SpawnZombieAt(spot.position, spot.position, 0f, ZombieKind.Sniper, 0f);
        int n = Mathf.Max(0, wave - sniperFirstWave);
        float interval = Mathf.Max(3.5f, 7f - 0.2f * n) * Mathf.Max(1f, DynamicDifficulty.SpawnIntervalFactor);
        float flight = Mathf.Max(sniperBulletMinSeconds, sniperBulletSeconds - 0.08f * n);
        sniper.SetSniperPace(interval, flight);
        hud.ShowFloatingText(sniper.LabelAnchor, "SNIPER!", Palette.WordSniper, true);
        return true;
    }

    // ---- Spreading a wave out ----
    // Each zombie of a wave gets the free BEARING (direction from the player,
    // left / right of where they face) farthest from every other zombie's,
    // leaning toward its own door's side so the paths do not all cross, and
    // every other one stands a row further back. They walk there on a curve
    // (Zombie.ApproachGoal), so a wave fans out in front of the player.

    private bool spreadApproach;          // true while a normal wave runs (not the guided wave, the boss or a ride)
    private const float FanHalfWidth = 40f;  // degrees left / right of straight ahead (the screen shows about 45)
    private const float BackRow = 1.8f;      // metres further back for the second row
    private int approachCount;

    private void AssignApproach(Zombie zombie, Vector3 door)
    {
        if (!spreadApproach || CurrentEncounter == null || zombie.Kind == ZombieKind.Spitter || zombie.Kind == ZombieKind.Sniper || spawningRear)
        {
            return;
        }
        Vector3 facing = CurrentEncounter.Facing;
        Vector3 toDoor = door - player.position;
        toDoor.y = 0f;
        float doorSide = Mathf.Clamp(Vector3.SignedAngle(facing, toDoor, Vector3.up), -FanHalfWidth, FanHalfWidth);

        float best = doorSide;
        float bestScore = float.MinValue;
        for (float bearing = -FanHalfWidth; bearing <= FanHalfWidth + 0.01f; bearing += 5f)
        {
            float nearest = 180f;
            foreach (Zombie other in aliveZombies)
            {
                if (other != zombie && other != null && other.IsAlive && other.HasApproach)
                {
                    nearest = Mathf.Min(nearest, Mathf.Abs(Mathf.DeltaAngle(bearing, other.ApproachBearing)));
                }
            }
            float score = Mathf.Min(nearest, 60f) - 0.25f * Mathf.Abs(bearing - doorSide);
            if (score > bestScore)
            {
                bestScore = score;
                best = bearing;
            }
        }
        approachCount += 1;
        zombie.SetApproach(best, approachCount % 2 == 0 ? BackRow : 0f);
    }

    // The order new kinds are introduced in (the easiest first).
    private static readonly ZombieKind[] IntroOrder =
    {
        ZombieKind.Explosive, ZombieKind.Runner, ZombieKind.Splitter, ZombieKind.Ghost,
        ZombieKind.Armored, ZombieKind.Brute, ZombieKind.Spitter
    };

    // Each kind in the plan the player has not met yet: wait for a clear
    // field, a short breather, then ONE of it (its hint says what it does);
    // the next one only when it is dead. A first WORD CHAIN pair the same way.
    private IEnumerator IntroduceNewKinds(ZombieKind[] plan, bool hasChain, Encounter encounter, float speed)
    {
        List<SpawnPoint> points = encounter.SpawnPoints;
        if (points.Count == 0)
        {
            yield break;
        }

        int door = Random.Range(0, points.Count);

        foreach (ZombieKind kind in IntroOrder)
        {
    #if UNITY_EDITOR
            if (debugCompletingWave) yield break;
    #endif

            if (seenKinds.Contains(kind) || System.Array.IndexOf(plan, kind) < 0)
            {
                continue;
            }

            yield return UntilFieldClear();

    #if UNITY_EDITOR
            if (debugCompletingWave) yield break;
    #endif

            yield return new WaitForSeconds(1.2f);

    #if UNITY_EDITOR
            if (debugCompletingWave) yield break;
    #endif

            SpawnPoint point = points[door++ % points.Count];
            if (point.Door != null)
            {
                point.Door.BurstOpen();
            }
            SpawnZombie(point, kind, speed);

            // Never a lesson on its own: two normal zombies come from another door too.
            SpawnPoint other = OtherSidePoint(point, points, encounter);
            if (other == null && points.Count > 1)
            {
                other = points[door % points.Count];
            }

            if (other != null)
            {
                yield return new WaitForSeconds(1.5f);

    #if UNITY_EDITOR
                if (debugCompletingWave) yield break;
    #endif

                if (other.Door != null)
                {
                    other.Door.BurstOpen();
                }
                SpawnZombieInLane(other, ZombieKind.Normal, speed, -PackLaneWidth * 0.5f);

                yield return new WaitForSeconds(PackStagger);

    #if UNITY_EDITOR
                if (debugCompletingWave) yield break;
    #endif

                SpawnZombieInLane(other, ZombieKind.Normal, speed, PackLaneWidth * 0.5f);
            }

            yield return UntilFieldClear();

    #if UNITY_EDITOR
            if (debugCompletingWave) yield break;
    #endif
        }

        if (hasChain && !chainSeen)
        {
            yield return UntilFieldClear();

    #if UNITY_EDITOR
            if (debugCompletingWave) yield break;
    #endif

            yield return new WaitForSeconds(1.2f);

    #if UNITY_EDITOR
            if (debugCompletingWave) yield break;
    #endif

            SpawnPoint point = points[door++ % points.Count];
            if (point.Door != null)
            {
                point.Door.BurstOpen();
            }

            if (SpawnChainPair(point, points, speed))
            {
                Tutorial.Once("chain", "WORD CHAIN: type the longer word to shoot both.", 6f);
                chainSeen = true;

                yield return UntilFieldClear();

    #if UNITY_EDITOR
                if (debugCompletingWave) yield break;
    #endif
            }
        }
    }

    private IEnumerator UntilFieldClear()
    {
        while (aliveZombies.Count > 0)
        {
            yield return null;
        }
    }

    // The "wave_start" analytics event: what this wave PLANS to send. (On the
    // Hard level some normal zombies turn into shifters as they spawn; the
    // "zombie" events say what really came.)
    private void LogWaveStart(ZombieKind[] plan, int chainPairs, float speed, float interval, Encounter encounter)
    {
        int[] planned = new int[System.Enum.GetValues(typeof(ZombieKind)).Length];
        foreach (ZombieKind kind in plan)
        {
            planned[(int)kind] += 1;
        }

        AnalyticsEvent e = Analytics.NewEvent("wave_start");
        e.Add("boss_fight", false);
        e.Add("zombies_planned", plan.Length);
        for (int kind = 0; kind < planned.Length; kind++)
        {
            e.Add("planned_" + ((ZombieKind)kind).ToString().ToLowerInvariant(), planned[kind]);
        }
        e.Add("chain_pairs", chainPairs);
        e.Add("zombie_speed", speed);
        e.Add("spawn_interval", interval);
        e.Add("group_size", encounter.GroupSize);
        e.Add("map_view", IsMapViewWave);
        e.Add("barrels", ActiveBarrels.Count);
        e.Add("crates", activeCrates.Count);
        DynamicDifficulty.AddTo(e);
        e.Add("dda_pace_factor", DynamicDifficulty.PaceFactor);
        e.Add("dda_spawn_factor", DynamicDifficulty.SpawnIntervalFactor); // zombie_speed and spawn_interval above are the level's own; these scale them
        e.Add("dda_pack_bonus", DynamicDifficulty.PackBonus);              // added to group_size
        Analytics.AddPlayerState(e);
        Analytics.Send(e);
    }

    // The "wave_start" event of Normal's guided first wave (GuidedIntro sends
    // its own zombies one lesson at a time, so there is no plan to log). The
    // dashboard needs it to count the players who reached wave 1's fight.
    private void LogGuidedWaveStart()
    {
        AnalyticsEvent e = Analytics.NewEvent("wave_start");
        e.Add("boss_fight", false);
        e.Add("guided", true);
        e.Add("map_view", IsMapViewWave);
        e.Add("barrels", ActiveBarrels.Count);
        e.Add("crates", activeCrates.Count);
        DynamicDifficulty.AddTo(e);
        Analytics.AddPlayerState(e);
        Analytics.Send(e);
    }

    // One entry per zombie of the wave (in spawn order): which kind it is.
    private ZombieKind[] PlanKinds(int zombieCount, int wave)
    {
        List<ZombieKind> newEnemies = NewEnemiesFor(wave);
        ZombieKind[] plan = new ZombieKind[zombieCount + newEnemies.Count];
        int index = 0;
        foreach (ZombieKind kind in newEnemies)
        {
            plan[index] = kind; // first, so the wave's other special kinds never crowd them out
            index += 1;
        }
        index = Fill(plan, index, ZombieKind.Explosive, SpecialCount(wave, explosiveFirstWave, explosiveStartCount, explosivePerWave));
        index = Fill(plan, index, ZombieKind.Runner, SpecialCount(wave, runnerFirstWave, runnerStartCount, runnersPerWave));
        Fill(plan, index, ZombieKind.Armored, SpecialCount(wave, armoredFirstWave, armoredStartCount, armoredPerWave));
        // The rest stay ZombieKind.Normal (the default value).

        // Fisher-Yates shuffle: the special ones come at random moments.
        for (int i = plan.Length - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            ZombieKind swap = plan[i];
            plan[i] = plan[j];
            plan[j] = swap;
        }
        return plan;
    }

    // The NEW ENEMIES of a wave (Splitter, Ghost, Brute, Spitter), on top of its
    // zombies. A kind always comes in its first wave (so every kind gets shown);
    // the first wave with any of them has 1 (or one per kind that starts
    // there), and every later wave newEnemiesPerWave more, of kinds picked at
    // random among those already seen.
    private List<ZombieKind> NewEnemiesFor(int wave)
    {
        ZombieKind[] kinds = { ZombieKind.Splitter, ZombieKind.Ghost, ZombieKind.Brute, ZombieKind.Spitter };
        int[] firstWaves = { splitterFirstWave, ghostFirstWave, bruteFirstWave, spitterFirstWave };

        List<ZombieKind> result = new List<ZombieKind>();
        List<ZombieKind> unlocked = new List<ZombieKind>();
        int earliest = int.MaxValue;
        for (int i = 0; i < kinds.Length; i++)
        {
            earliest = Mathf.Min(earliest, firstWaves[i]);
            if (wave >= firstWaves[i])
            {
                unlocked.Add(kinds[i]);
                if (wave == firstWaves[i])
                {
                    result.Add(kinds[i]); // its first appearance
                }
            }
        }
        if (unlocked.Count == 0)
        {
            return result;
        }

        int wanted = Mathf.Max(result.Count, endlessMode
            ? 1 + (wave - earliest) / Mathf.Max(1, endlessSpecialGrowthWaves)  // Endless: slow growth
            : 1 + newEnemiesPerWave * (wave - earliest));
        while (result.Count < wanted)
        {
            result.Add(unlocked[Random.Range(0, unlocked.Count)]);
        }
        return result;
    }

    // Writes kind into plan from index on, count times (never past the end). Returns the next free index.
    private static int Fill(ZombieKind[] plan, int index, ZombieKind kind, int count)
    {
        for (int i = 0; i < count && index < plan.Length; i++)
        {
            plan[index] = kind;
            index += 1;
        }
        return index;
    }

    // ENDLESS keeps waves short: a special kind (or WORD CHAIN pair) comes ONCE
    // in its first wave and one more every endlessSpecialGrowthWaves waves,
    // whatever the level's own start / per-wave numbers say. Other levels: CountForWave.
    private int SpecialCount(int wave, int firstWave, int startCount, int perWave)
    {
        if (!endlessMode)
        {
            return CountForWave(wave, firstWave, startCount, perWave);
        }
        return wave < firstWave ? 0 : 1 + (wave - firstWave) / Mathf.Max(1, endlessSpecialGrowthWaves);
    }

    // How many special zombies of one kind a wave has: none before firstWave,
    // then startCount, plus perWave for every later wave.
    private static int CountForWave(int wave, int firstWave, int startCount, int perWave)
    {
        if (wave < firstWave)
        {
            return 0;
        }
        return startCount + perWave * (wave - firstWave);
    }

    // ---- WORD CHAIN pairs ----

    // Adds this wave's WORD CHAIN pairs to the plan: none before chainFirstWave,
    // then chainStartCount, plus chainPerWave for every later wave. Each pair is
    // two extra NORMAL zombies, next to each other in the plan (they come out at
    // the same moment, from two doors), put in at a random moment of the wave. pairStarts gets the
    // place of the first zombie of each pair.
    private ZombieKind[] AddChainPairs(ZombieKind[] plan, int wave, out HashSet<int> pairStarts)
    {
        pairStarts = new HashSet<int>();
        int pairs = SpecialCount(wave, chainFirstWave, chainStartCount, chainPerWave);
        if (endlessMode)
        {
            pairs = Mathf.Min(pairs, endlessMaxChainPairs);
        }
        if (pairs <= 0)
        {
            return plan;
        }

        // Each entry of 'units' is one zombie of the plan, or -1 for a whole pair.
        List<int> units = new List<int>();
        foreach (ZombieKind kind in plan)
        {
            units.Add((int)kind);
        }
        for (int p = 0; p < pairs; p++)
        {
            units.Insert(Random.Range(0, units.Count + 1), -1);
        }

        List<ZombieKind> result = new List<ZombieKind>();
        foreach (int unit in units)
        {
            if (unit < 0)
            {
                pairStarts.Add(result.Count);
                result.Add(ZombieKind.Normal);
                result.Add(ZombieKind.Normal);
            }
            else
            {
                result.Add((ZombieKind)unit);
            }
        }
        return result.ToArray();
    }

    // Two normal zombies at the same moment, but out of two DIFFERENT doors
    // (point, and another spawn point of the area), carrying a short word and a
    // longer word that starts with it (hunt / hunter). Both words are purple and
    // a purple line links them across the area (ChainLink): typing the long word
    // kills both. Returns false if no pair of words fits right now.
    private bool SpawnChainPair(SpawnPoint point, List<SpawnPoint> areaPoints, float speed)
    {
        // Same case for both words, so the long one still starts with the short
        // one; no chains on Hard / Extreme typing (punctuation would break them).
        string[] words = TypingSettings.StyleChainPair(WordBank.PickChainPair(UsedFirstLetters()));
        if (words == null && EasyTutorial.Active != null)
        {
            // Teach chains even when a saved typing setting normally disables them.
            words = WordBank.PickChainPair(UsedFirstLetters());
            if (words != null)
                for (int i = 0; i < words.Length; i++) words[i] = words[i].ToLowerInvariant();
        }
        if (words == null)
        {
            return false;
        }

        // The other door: any spawn point of the area but this one (an area
        // with a single spawn point uses it for both).
        SpawnPoint otherPoint = point;
        List<SpawnPoint> others = new List<SpawnPoint>();
        foreach (SpawnPoint candidate in areaPoints)
        {
            if (candidate != point)
            {
                others.Add(candidate);
            }
        }
        if (others.Count > 0)
        {
            otherPoint = others[Random.Range(0, others.Count)];
            if (otherPoint.Door != null)
            {
                otherPoint.Door.BurstOpen();
            }
        }

        // Which word comes out of which door is random too.
        bool shortHere = Random.value < 0.5f;
        Zombie shortOne = SpawnZombie(shortHere ? point : otherPoint, ZombieKind.Normal, speed, words[0]);
        Zombie longOne = SpawnZombie(shortHere ? otherPoint : point, ZombieKind.Normal, speed, words[1]);
        shortOne.MarkChainLinked();
        longOne.MarkChainLinked();
        ChainLink.Create(shortOne, longOne);

        chainSeen = true;
        return true;
    }

    // A zombie crawling out of the ground beside the boss (left and right in
    // turn), a runner now and then.
    private void SpawnBossExtra(Encounter encounter, int number)
    {
        Vector3 toPlayer = player.position - encounter.BossStand;
        toPlayer.y = 0f;
        Vector3 forward = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : Vector3.forward;
        Vector3 right = new Vector3(forward.z, 0f, -forward.x);
        float side = (number % 2 == 0 ? 1f : -1f) * Random.Range(3.5f, 6f);
        Vector3 at = encounter.BossStand + right * side + forward * Random.Range(1.5f, 3.5f);
        ZombieKind kind = number % 3 == 2 ? ZombieKind.Runner : ZombieKind.Normal;
        SpawnBossMinion(at, kind);
    }

    // Called by the Boss's STOMP: a zombie crawls out of the ground at 'at' and
    // walks at the player. A red one blown up next to the boss hurts the boss.
    public Zombie SpawnBossMinion(Vector3 at, ZombieKind kind)
    {
        Vector3 towardPlayer = player.position - at;
        towardPlayer.y = 0f;
        Vector3 exit = at + towardPlayer.normalized * 1.5f;
        return SpawnZombieAt(at, exit, 0.3f, kind, zombieSpeed + zombieSpeedPerWave * 2f);
    }

    // Spawns one zombie at the spawn point. forcedWord: its word (a WORD CHAIN
    // pair's); null = pick a word whose first letter is not on screen yet.
    private Zombie SpawnZombie(SpawnPoint point, ZombieKind kind, float speed, string forcedWord = null)
    {
        return SpawnZombieAt(SpawnFrom(point), point.Exit, point.Spread, kind, speed, forcedWord);
    }

    // ---- Where zombies come from: never out of thin air ----
    // A spawn point with a door: out of the building. One without (the end
    // of a walk, an arcade...) gets a small TOWER built over it when the
    // level starts: zombies appear inside it (unseen) and walk out of the
    // dark doorway on the side facing where they head. A spot where a tower
    // would stand in the ride's way (on the route) gets none: zombies appear
    // further back instead, at the first spot the camera cannot see.

    private const float TowerWidth = 3.6f;
    private const float TowerDepth = 3.2f;
    private const float TowerHeight = 5.2f;
    private const float RouteClearance = 4.5f;   // metres between a tower and the ride's path, at least
    private const float HideStep = 1.5f;         // looking for a hidden spot: this much further back each try
    private const float HideMax = 24f;           // ...up to this far

    private readonly HashSet<SpawnPoint> exposedPoints = new HashSet<SpawnPoint>(); // no door, no tower
    private readonly Dictionary<SpawnPoint, Vector3> spawnFrom = new Dictionary<SpawnPoint, Vector3>(); // where its zombies really appear

    // Would a tower here overlap a building, a wall or a pier? (Props, doors,
    // gates and the ground do not count.)
    private static bool TowerBlocked(Vector3 position, Vector3 outward)
    {
        Collider[] hits = Physics.OverlapBox(new Vector3(position.x, TowerHeight * 0.5f + 0.3f, position.z),
            new Vector3(TowerWidth * 0.5f, TowerHeight * 0.5f - 0.2f, TowerDepth * 0.5f), Quaternion.LookRotation(outward),
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider hit in hits)
        {
            if (IsScenery(hit)) return true;
        }
        return false;
    }

    private static bool IsScenery(Collider hit)
    {
        return hit != null && hit.attachedRigidbody == null && hit.bounds.max.y > 1f
            && hit.GetComponentInParent<Barrel>() == null && hit.GetComponentInParent<SupplyCrate>() == null
            && hit.GetComponentInParent<Door>() == null && hit.GetComponentInParent<Gate>() == null
            && hit.GetComponentInParent<Zombie>() == null;
    }

    // Where the zombies of a wall gate appear: INSIDE the wall's collider, so
    // they walk out of it (a zombie is never stopped by what it starts in).
    // Behind a thin wall that point could be outside it again, on the far
    // side - then the wall would block them for ever - so if no point inside
    // is found, they appear in the gate itself.
    private static Vector3 InsideWall(RaycastHit wall, Vector3 face)
    {
        Vector3 surface = new Vector3(wall.point.x, 0f, wall.point.z);
        for (float depth = 0.25f; depth <= 1.5f; depth += 0.25f)
        {
            Vector3 probe = surface - face * depth + Vector3.up * 1f;
            if ((wall.collider.ClosestPoint(probe) - probe).sqrMagnitude < 0.0001f)
            {
                return new Vector3(probe.x, 0f, probe.z);
            }
        }
        return surface + face * 0.4f;
    }

    // The wall the zombies of this point come through: looking back from
    // where they walk to, the first building in the way.
    private static bool FindWall(SpawnPoint point, Vector3 outward, out RaycastHit wall)
    {
        Vector3 from = new Vector3(point.Exit.x, 1.2f, point.Exit.z) + outward * 0.5f;
        float reach = Vector3.Distance(new Vector3(point.Exit.x, 0f, point.Exit.z), new Vector3(point.Position.x, 0f, point.Position.z)) + 4f;
        foreach (RaycastHit hit in Physics.RaycastAll(from, -outward, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                     .OrderBy(h => h.distance))
        {
            if (IsScenery(hit.collider))
            {
                wall = hit;
                return true;
            }
        }
        wall = default(RaycastHit);
        return false;
    }

    // The direction among the nearest building's four sides closest to 'outward',
    // so a tower stands square to the street like the buildings do.
    private static Vector3 SquareToStreets(Vector3 position, Vector3 outward)
    {
        Collider nearest = null;
        float best = float.MaxValue;
        foreach (Collider hit in Physics.OverlapSphere(position, 25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (!IsScenery(hit) || hit.bounds.size.y < 3f) continue;
            float distance = Vector3.Distance(hit.ClosestPoint(position), position);
            if (distance < best)
            {
                best = distance;
                nearest = hit;
            }
        }
        if (nearest == null) return outward;
        Vector3 bestAxis = outward;
        float bestDot = -2f;
        for (int i = 0; i < 4; i++)
        {
            Vector3 axis = Quaternion.Euler(0f, nearest.transform.eulerAngles.y + 90f * i, 0f) * Vector3.forward;
            float dot = Vector3.Dot(axis, outward);
            if (dot > bestDot)
            {
                bestDot = dot;
                bestAxis = axis;
            }
        }
        return bestDot > 0.5f ? bestAxis : outward; // never turned more than 60 degrees
    }

    // A gate set into a building's wall: a stone frame, a dark opening, the light over it.
    private static void BuildWallGate(string name, Vector3 on, Vector3 face, Material wall, Material trim, Material lamp, Material hazard, Material doorway)
    {
        GameObject gate = new GameObject("Wall Gate (" + name + ")");
        gate.transform.SetPositionAndRotation(new Vector3(on.x, 0f, on.z), Quaternion.LookRotation(face));
        float doorWidth = TowerWidth - 0.9f;
        Shapes.Block(PrimitiveType.Cube, "Doorway", gate.transform, new Vector3(0f, 1.4f, 0.03f), new Vector3(doorWidth, 2.8f, 0.04f), doorway);
        for (int side = -1; side <= 1; side += 2)
        {
            Shapes.Block(PrimitiveType.Cube, "Gate Post", gate.transform, new Vector3(side * (doorWidth * 0.5f + 0.14f), 1.5f, 0.1f),
                new Vector3(0.28f, 3.0f, 0.2f), trim);
        }
        Shapes.Block(PrimitiveType.Cube, "Gate Lintel", gate.transform, new Vector3(0f, 3.0f, 0.12f), new Vector3(doorWidth + 0.7f, 0.3f, 0.26f), trim);
        Shapes.Block(PrimitiveType.Cube, "Gate Light", gate.transform, new Vector3(0f, 3.4f, 0.08f), new Vector3(doorWidth * 0.55f, 0.14f, 0.1f), lamp);
        Shapes.Block(PrimitiveType.Cube, "Threshold", gate.transform, new Vector3(0f, 0.02f, 0.5f), new Vector3(doorWidth + 0.5f, 0.03f, 0.35f), hazard);
    }

    private void BuildSpawnCover()
    {
        // The whole ride as a line on the ground.
        List<Vector3> ride = new List<Vector3> { level.StartPosition };
        foreach (Encounter encounter in level.Encounters)
        {
            ride.AddRange(encounter.Route);
        }

        Material wall = Palette.Lit(new Color(0.30f, 0.28f, 0.27f));    // dark stone, like the map's walls
        Material trim = Palette.Lit(new Color(0.20f, 0.19f, 0.19f));
        Material roof = Palette.Lit(new Color(0.34f, 0.19f, 0.15f));    // clay tile
        Material lamp = Palette.Unlit(new Color(1.00f, 0.62f, 0.22f));  // the warning light: "they come out here"
        Material hazard = Palette.Lit(new Color(0.62f, 0.50f, 0.14f));
        Material doorway = Palette.Lit(new Color(0.03f, 0.03f, 0.05f));
        foreach (Encounter encounter in level.Encounters)
        {
            foreach (SpawnPoint point in encounter.SpawnPoints)
            {
                if (point.Door != null)
                {
                    continue;
                }
                if (DistanceToLine(point.Position, ride) < RouteClearance + TowerDepth * 0.5f)
                {
                    exposedPoints.Add(point);
                    continue;
                }
                Vector3 outward = point.Exit - point.Position;
                outward.y = 0f;
                if (outward.sqrMagnitude < 0.01f)
                {
                    outward = encounter.StopPosition - point.Position;
                    outward.y = 0f;
                }
                outward.Normalize();

                // Inside or against a building: no tower stuck into its wall.
                // The gate goes ON the wall, facing out, and the zombies come
                // from just behind it (out of the building, like a real door).
                RaycastHit wallHit;
                if (TowerBlocked(point.Position, outward) && FindWall(point, outward, out wallHit))
                {
                    Vector3 face = wallHit.normal;
                    face.y = 0f;
                    face = face.sqrMagnitude > 0.01f ? face.normalized : outward;
                    BuildWallGate(point.name, wallHit.point, face, wall, trim, lamp, hazard, doorway);
                    spawnFrom[point] = InsideWall(wallHit, face);
                    continue;
                }

                // Free-standing: square to the streets (the nearest building's
                // sides), and moved back out of anything it would overlap.
                outward = SquareToStreets(point.Position, outward);
                Vector3 at = new Vector3(point.Position.x, 0f, point.Position.z);
                // (Only the tower moves, and never so far that the spawn point
                // leaves its footprint: the zombies keep the team's own spot,
                // whose way out is known to be clear.)
                for (float back = 0f; back <= 1.25f && TowerBlocked(at, outward); back += 0.25f)
                {
                    at = new Vector3(point.Position.x, 0f, point.Position.z) - outward * back;
                }
                GameObject tower = new GameObject("Spawn Tower (" + point.name + ")");
                tower.transform.SetPositionAndRotation(at, Quaternion.LookRotation(outward));
                Shapes.Block(PrimitiveType.Cube, "Body", tower.transform, new Vector3(0f, TowerHeight * 0.5f, 0f),
                    new Vector3(TowerWidth, TowerHeight, TowerDepth), wall);
                // A tiled roof with eaves, a stone band, and corner posts.
                Shapes.Block(PrimitiveType.Cube, "Roof", tower.transform, new Vector3(0f, TowerHeight + 0.2f, 0f),
                    new Vector3(TowerWidth + 0.7f, 0.4f, TowerDepth + 0.7f), roof);
                Shapes.Block(PrimitiveType.Cube, "Roof Top", tower.transform, new Vector3(0f, TowerHeight + 0.55f, 0f),
                    new Vector3(TowerWidth - 0.6f, 0.3f, TowerDepth - 0.6f), roof);
                Shapes.Block(PrimitiveType.Cube, "Band", tower.transform, new Vector3(0f, TowerHeight * 0.70f, 0f),
                    new Vector3(TowerWidth + 0.12f, 0.25f, TowerDepth + 0.12f), trim);
                Shapes.Block(PrimitiveType.Cube, "Plinth", tower.transform, new Vector3(0f, 0.2f, 0f),
                    new Vector3(TowerWidth + 0.16f, 0.4f, TowerDepth + 0.16f), trim);
                // The gate: a dark opening in a stone frame, wide enough for a pack walking side by side.
                float front = TowerDepth * 0.5f;
                float doorWidth = TowerWidth - 0.9f;
                Shapes.Block(PrimitiveType.Cube, "Doorway", tower.transform, new Vector3(0f, 1.4f, front + 0.01f),
                    new Vector3(doorWidth, 2.8f, 0.04f), doorway);
                for (int side = -1; side <= 1; side += 2)
                {
                    Shapes.Block(PrimitiveType.Cube, "Gate Post", tower.transform, new Vector3(side * (doorWidth * 0.5f + 0.14f), 1.5f, front + 0.08f),
                        new Vector3(0.28f, 3.0f, 0.2f), trim);
                }
                Shapes.Block(PrimitiveType.Cube, "Gate Lintel", tower.transform, new Vector3(0f, 3.0f, front + 0.1f),
                    new Vector3(doorWidth + 0.7f, 0.3f, 0.26f), trim);
                // The light over the gate and the worn stripe in front of it: both
                // say "watch here" before the first zombie walks out.
                Shapes.Block(PrimitiveType.Cube, "Gate Light", tower.transform, new Vector3(0f, 3.4f, front + 0.06f),
                    new Vector3(doorWidth * 0.55f, 0.14f, 0.1f), lamp);
                Shapes.Block(PrimitiveType.Cube, "Threshold", tower.transform, new Vector3(0f, 0.02f, front + 0.5f),
                    new Vector3(doorWidth + 0.5f, 0.03f, 0.35f), hazard);
            }
        }
    }

    // Where a zombie of this spawn point appears: the point itself (inside
    // its building or tower), or for an exposed one the nearest spot further
    // back (away from its exit) that the camera cannot see.
    private Vector3 SpawnFrom(SpawnPoint point)
    {
        Vector3 moved;
        if (spawnFrom.TryGetValue(point, out moved))
        {
            return moved; // inside its wall gate, or its tower moved clear of a wall
        }
        if (!exposedPoints.Contains(point) || CameraDirector.MapBlend > 0.5f)
        {
            return point.Position;
        }
        Vector3 back = point.Position - point.Exit;
        back.y = 0f;
        if (back.sqrMagnitude < 0.01f)
        {
            return point.Position;
        }
        back.Normalize();
        for (float along = 0f; along <= HideMax; along += HideStep)
        {
            Vector3 spot = point.Position + back * along;
            if (!CanBeSeen(spot))
            {
                return spot;
            }
        }
        return point.Position + back * HideMax; // nothing hides it: at least far away
    }

    private static float DistanceToLine(Vector3 point, List<Vector3> line)
    {
        float best = float.MaxValue;
        Vector3 p = new Vector3(point.x, 0f, point.z);
        for (int i = 0; i + 1 < line.Count; i++)
        {
            Vector3 a = new Vector3(line[i].x, 0f, line[i].z);
            Vector3 b = new Vector3(line[i + 1].x, 0f, line[i + 1].z);
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            best = Mathf.Min(best, (a + ab * t - p).magnitude);
        }
        return best;
    }

    // Like SpawnZombie, but 'lane' metres to the side of the door (across the
    // way the zombie walks out), so the zombies of a pack walk side by side.
    private Zombie SpawnZombieInLane(SpawnPoint point, ZombieKind kind, float speed, float lane)
    {
        Vector3 walk = point.Exit - point.Position;
        walk.y = 0f;
        Vector3 across = walk.sqrMagnitude > 0.001f ? new Vector3(walk.z, 0f, -walk.x).normalized : Vector3.right;
        Vector3 shift = across * lane;
        return SpawnZombieAt(SpawnFrom(point) + shift * 0.5f, point.Exit + shift, point.Spread * 0.5f, kind, speed);
    }

    // A spawn point on the other side of the player's view (left / right of the
    // direction faced at the stop) from 'point', or null if there is none.
    private static SpawnPoint OtherSidePoint(SpawnPoint point, List<SpawnPoint> points, Encounter encounter)
    {
        Vector3 facing = encounter.Facing;
        Vector3 right = new Vector3(facing.z, 0f, -facing.x);
        float side = Vector3.Dot(point.Exit - encounter.StopPosition, right);

        List<SpawnPoint> others = new List<SpawnPoint>();
        foreach (SpawnPoint candidate in points)
        {
            float candidateSide = Vector3.Dot(candidate.Exit - encounter.StopPosition, right);
            if (candidate != point && candidateSide * side < 0f)
            {
                others.Add(candidate);
            }
        }
        return others.Count > 0 ? others[Random.Range(0, others.Count)] : null;
    }

    // The same, from any spot: the zombie appears at spawnAt (plus a random
    // offset up to spread metres), walks to exitAt, then at the player.
    private Zombie SpawnZombieAt(Vector3 spawnAt, Vector3 exitAt, float spread, ZombieKind kind, float speed, string forcedWord = null)
    {
        // Hard / Extreme typing: every few normal zombies is a SHIFTER (its word
        // changes while nobody types it). Never one with a set word (a chain pair).
        if (EasyTutorial.Active == null && kind == ZombieKind.Normal && forcedWord == null && TypingSettings.HasShifters
            && normalSpawns++ % TypingSettings.ShifterEvery == 1)
        {
            kind = ZombieKind.Shifter;
        }
        // A small random offset so a pack does not stand in one spot.
        Vector2 offset = Random.insideUnitCircle * spread;
        Vector3 side = new Vector3(offset.x, 0f, offset.y);
        Vector3 position = spawnAt + side;
        Vector3 exit = exitAt + side * 0.5f;

        string word = forcedWord;
        if (word == null)
        {
            List<char> used = UsedFirstLetters();
            if (kind == ZombieKind.Armored)
            {
                word = WordBank.PickArmorWord(used);
            }
            else if (kind == ZombieKind.Brute)
            {
                word = WordBank.PickPhrase(used); // 2-3 words, typed with the spaces
            }
            else if (kind == ZombieKind.Splitter)
            {
                word = WordBank.PickSplitterWord(used); // a word that breaks in two
            }
            else
            {
                // The Hard forest gives normal zombies long words.
                bool longWord = HardLevel.Active != null && (kind == ZombieKind.Normal || kind == ZombieKind.Shifter);
                word = WordBank.PickWord(used, longWord ? ZombieKind.Explosive : kind);
            }
        }

        Quaternion rotation = Quaternion.identity;
        Vector3 walk = exit - position;
        walk.y = 0f;
        if (walk.sqrMagnitude > 0.001f)
        {
            rotation = Quaternion.LookRotation(walk);
        }

        Zombie zombie = Instantiate(zombiePrefab, position, rotation);
        zombie.Setup(word, speed, player, this, kind, exit);
        aliveZombies.Add(zombie);
        seenKinds.Add(kind);
        Almanac.Discover(kind);
        AssignApproach(zombie, exit);

        // Born during a FRENZY: a short word right away (its real word comes back with the others).
        if (Powers.IsFrenzy)
        {
            zombie.EnterFrenzy(WordBank.PickFrenzyWord(UsedFirstLetters()));
        }

        // The first time each special kind shows up, say what it does.
        if (kind == ZombieKind.Shifter)
        {
            Tutorial.Once("shifter", "SHIFTER: its word changes. Start typing it to lock it.", 6f);
        }
        else if (kind == ZombieKind.Explosive)
        {
            Tutorial.Once("explosive", "RED ZOMBIE: its blast kills every zombie in its ring.", 6f);
        }
        else if (kind == ZombieKind.Runner)
        {
            Tutorial.Once("runner", "RUNNER: fast. Shoot it first.", 6f);
        }
        else if (kind == ZombieKind.Armored)
        {
            Tutorial.Once("armored", "ARMORED: one word breaks the armor, the next one kills.", 6f);
        }
        else if (kind == ZombieKind.Splitter)
        {
            Tutorial.Once("splitter", "SPLITTER: it splits in two. Each half hides in a new word.", 6f);
        }
        else if (kind == ZombieKind.Ghost)
        {
            Tutorial.Once("ghost", "GHOST: its word fades away. Remember it.", 6f);
        }
        else if (kind == ZombieKind.Brute)
        {
            Tutorial.Once("brute", "BRUTE: type the whole phrase, spaces too.", 6f);
        }
        else if (kind == ZombieKind.Spitter)
        {
            Tutorial.Once("spitter", "SPITTER: pop its acid by typing the glob's word.", 6f);
        }
        else if (kind == ZombieKind.Sniper)
        {
            Tutorial.Once("sniper", "SNIPER on the stands: type its bullet before it hits, then its own word.", 7f);
        }
        return zombie;
    }

    private static void Shuffle(List<SpawnPoint> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            SpawnPoint swap = list[i];
            list[i] = list[j];
            list[j] = swap;
        }
    }

    // ---- Barrels and supply crates of the area ----

    // Gives every barrel and crate of the encounter a word: they can be typed now.
    private void ActivateProps(Encounter encounter)
    {
        foreach (Barrel barrel in encounter.Barrels)
        {
            ActivateProp(barrel);
        }
        foreach (SupplyCrate crate in encounter.Crates)
        {
            ActivateProp(crate);
        }
    }

    // Every barrel and box of the fight being fought (the guided wave is over).
    public void ActivateAllProps()
    {
        if (CurrentEncounter != null && fightOn)
        {
            ActivateProps(CurrentEncounter);
        }
    }

    // One barrel gets its word (nothing happens if it already has one or is gone).
    public void ActivateProp(Barrel barrel)
    {
        if (barrel != null && !barrel.IsExploded && !ActiveBarrels.Contains(barrel))
        {
            barrel.Activate(WordBank.PickBarrelWord(UsedFirstLetters()), hud);
            ActiveBarrels.Add(barrel);
            LogProp("barrel", barrel.Word, barrel.Position, Barrel.BlastRadius);
        }
    }

    public void ActivateProp(SupplyCrate crate)
    {
        if (crate != null && !crate.IsOpened && crate.gameObject.activeInHierarchy && !activeCrates.Contains(crate))
        {
            crate.Activate(WordBank.PickCrateWord(crate.Kind, UsedFirstLetters()), hud);
            activeCrates.Add(crate);
            LogProp("crate_" + crate.Kind.ToString().ToLowerInvariant(), crate.Word, crate.Position, 0f);
        }
    }

    // The "prop" analytics event: a barrel or crate got its word (it can be typed now).
    private static void LogProp(string kind, string word, Vector3 position, float blastRadius)
    {
        AnalyticsEvent e = Analytics.NewEvent("prop");
        e.Add("kind", kind);
        e.Add("word", word);
        if (blastRadius > 0f)
        {
            e.Add("blast_radius", blastRadius);
        }
        e.Add("x", position.x);
        e.Add("z", position.z);
        Analytics.Send(e);
    }

    // The fight is over: barrels and crates left behind cannot be typed any more.
    private void DeactivateProps()
    {
        foreach (Barrel barrel in ActiveBarrels)
        {
            if (barrel != null && !barrel.IsExploded)
            {
                barrel.Deactivate();
            }
        }
        ActiveBarrels.Clear();

        foreach (SupplyCrate crate in activeCrates)
        {
            if (crate != null && !crate.IsOpened)
            {
                crate.Deactivate();
            }
        }
        activeCrates.Clear();
        RemoveMedkit();
    }

    // An unused dropped medkit does not carry over to the next wave.
    private void RemoveMedkit()
    {
        if (medkit != null)
        {
            medkit.Deactivate();
            Destroy(medkit.gameObject);
        }
        medkit = null;
    }

    // Explains barrels and crates the first time they appear (a few seconds
    // into the fight, so it does not hide the first hint).
    private IEnumerator ShowPropHints()
    {
        yield return new WaitForSeconds(6f);
        foreach (Barrel barrel in ActiveBarrels)
        {
            if (barrel != null && barrel.IsAlive)
            {
                Tutorial.Once("barrel", "BARREL: type its word to blast every zombie near it.", 7f);
                break;
            }
        }

        yield return new WaitForSeconds(7f);
        foreach (SupplyCrate crate in activeCrates)
        {
            if (crate != null && crate.IsAlive)
            {
                Tutorial.Once("crate", "ENERGY BOX: type its word for +" + SupplyCrate.EnergyAmount + " energy.", 6f);
                break;
            }
        }
    }

    // ---- The Hydra (Endless, wave 15, 25...) ----

    private IEnumerator RunHydraFight(Encounter encounter, int level)
    {
        CameraDirector.Shake(0.4f);
        hydra = Hydra.Create(encounter.BossStand, player.position, this, hud, player, level);
        hud.ShowBossBar(level > 1 ? Hydra.BossName + "  LV " + level : Hydra.BossName);
        Tutorial.Once("hydra", "THE HYDRA: type a head's word to CUT it, then type the burning stump's word to SEAR it before two heads grow back!", 8f);

        AnalyticsEvent e = Analytics.NewEvent("wave_start");
        e.Add("boss_fight", true);
        e.Add("boss", "hydra");
        e.Add("boss_level", level);
        Analytics.AddPlayerState(e);
        Analytics.Send(e);

        // A few zombies keep coming while the player is doing well, as with the other boss.
        float nextExtra = Time.time + 10f;
        int extraSide = 0;
        while (hydra != null && hydra.IsAlive)
        {
            GameManager game = GameManager.Instance;
            float healthy = game.MaxHealth > 0 ? (float)game.Health / game.MaxHealth : 0f;
            if (Time.time >= nextExtra && game.State == GameState.Playing)
            {
                if (healthy >= 0.6f && aliveZombies.Count < 3)
                {
                    SpawnBossExtra(encounter, extraSide++);
                }
                nextExtra = Time.time + (healthy >= 0.9f ? 8f : 14f);
            }
            yield return null;
        }

        foreach (Zombie minion in new List<Zombie>(aliveZombies))
        {
            minion.KillByBlast(hydra != null ? hydra.BodyCenter : encounter.BossStand, "boss_died");
        }
        yield return new WaitForSeconds(1.5f);
        hydra = null;
        hud.HideBossBar();
    }

    // ---- The boss ----

    // bossNumber: 1 for the first boss; ENDLESS's later bosses (2, 3...) have
    // more health (endlessBossHealthGrowth each) and call their zombies sooner.
    private IEnumerator RunBossFight(Encounter encounter, int bossNumber = 1)
    {
        int growth = Mathf.Max(0, bossNumber - 1);
        #if UNITY_EDITOR
        currentWaveActive = true;
        debugCompletingWave = false;
        debugBossFightActive = true;
        #endif
        // 1. The boss appears where it fights.
        CameraDirector.Shake(0.4f);
        boss = Boss.Create(encounter.BossStand, player.position, this, hud, 1f + endlessBossHealthGrowth * growth);
        hud.ShowBossBar(growth > 0 ? bossName + "  LV " + bossNumber : bossName);

        AnalyticsEvent e = Analytics.NewEvent("wave_start");
        e.Add("boss_fight", true);
        e.Add("boss_health", boss.Health);
        e.Add("barrels", ActiveBarrels.Count);
        e.Add("crates", activeCrates.Count);
        Analytics.AddPlayerState(e);
        Analytics.Send(e);

        // 2. Wait until it is dead. While the player is (nearly) unhurt,
        //    zombies keep crawling out on both sides of the boss: a strong
        //    player gets a real fight (faster the longer they stay flawless).
        float nextExtra = Time.time + 8f;
        int extraSide = 0;
        while (boss.IsAlive)
        {
            GameManager game = GameManager.Instance;
            float healthy = game.MaxHealth > 0 ? (float)game.Health / game.MaxHealth : 0f;
            if (Time.time >= nextExtra && game.State == GameState.Playing)
            {
                if (healthy >= 0.6f && aliveZombies.Count < 4)
                {
                    SpawnBossExtra(encounter, extraSide++);
                }
                float interval = healthy >= 0.9f ? Mathf.Lerp(7f, 4f, DynamicDifficulty.Flawless / 0.9f) : 12f;
                interval /= 1f + 0.15f * growth; // a later boss calls its zombies sooner
                nextExtra = Time.time + interval;
            }
            yield return null;
        }

        // Zombies it summoned fall down with it.
        foreach (Zombie minion in new List<Zombie>(aliveZombies))
        {
            minion.KillByBlast(boss.BodyCenter, "boss_died");
        }

        // 3. Let it sink into the ground.
        yield return new WaitForSeconds(1.5f);
        boss = null;
        hud.HideBossBar();
        #if UNITY_EDITOR
        currentWaveActive = false;
        debugBossFightActive = false;
        #endif
    }
}
