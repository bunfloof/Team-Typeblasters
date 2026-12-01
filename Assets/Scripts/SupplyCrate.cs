// SupplyCrate.cs
// ---------------------------------------------------------------------------
// A supply crate: a sci-fi supply cell standing in the level (see PropLook). While its area
// is being fought it shows a word. Typing the word shoots it open and gives
// its reward (the word itself hints at what is inside):
//   Health - green cross, green word:  +HealAmount health
//   Energy - teal slits, teal word:    +EnergyAmount skill energy (the same
//            teal as the ENERGY number on the HUD, so it reads "energy")
// Grabbing one costs time while zombies keep walking: a small gamble.
//
// How it is used:
//   Scene:       a crate prefab (Assets/Prefabs: SupplyCrate is the health
//                crate; LureCrate and FreezeCrate are variants of it that are
//                now both ENERGY crates - they used to give a lure bomb or a
//                freeze, which made no sense once powers ran on energy), placed
//                under a fight (an Encounter): it belongs to that fight.
//   WaveSpawner: crate.Activate(word, hud) when the player arrives in its area,
//                crate.Deactivate() when the player leaves.
//   Bullet:      CompleteWord() when the player's last shot hits it.
//
// After it is opened the cube is gone, but the empty "SupplyCrate" object
// stays with IsOpened = true, so lists that still hold it never point at a
// destroyed object.
// ---------------------------------------------------------------------------
using TMPro;
using UnityEngine;

public enum SupplyKind
{
    Health,
    Energy
}

public class SupplyCrate : MonoBehaviour, ITypingTarget
{
    public const int HealAmount = 30;

    // Energy in an energy crate, always the same. 7: a level had two lure
    // crates (6 energy each) and two freeze crates (8 each), 28 energy in all;
    // four energy crates at 7 give the same 28, so the energy balance (typed
    // kills earn 1, cap 20, powers cost 6 / 8 / 12 / 18) does not change. One
    // crate is a bit more than a lure bomb, about a third of the cap.
    public const int EnergyAmount = 7;

    private const float Size = 0.8f;            // metres (the prefab's cube is this big)
    private const float LabelAboveTop = 0.35f;

    [SerializeField] private SupplyKind kind = SupplyKind.Health; // what is inside (the cube's colour shows it)
    [SerializeField] private GameObject cube;                      // the coloured cube (it keeps its collider)

    private bool isActive;                      // true between Activate and Deactivate
    private HUD hud;

    // Anything but a health crate is an ENERGY crate (old scenes saved lure
    // = 1 and freeze = 2 kinds: both are energy crates now).
    public SupplyKind Kind
    {
        get { return kind == SupplyKind.Health ? SupplyKind.Health : SupplyKind.Energy; }
    }

    // The sci-fi look (PropLook): a graphite cell in a gunmetal frame with a
    // teal slit (energy) or a green cross (health) on every side, lit while
    // it can be typed. Its prefab still carries the old flat material.
    private PropLook.Lights lights;

    private void Awake()
    {
        if (cube != null)
        {
            lights = PropLook.DressCrate(cube, Kind == SupplyKind.Health);
        }
    }

    private void Update()
    {
        PropLook.Animate(lights, isActive && !IsOpened);
    }

    // True once it has been opened.
    public bool IsOpened { get; private set; }

    // ---- Medkit drops ----
    // Health is not a word under the health bar any more: when the player is
    // hurt, WaveSpawner drops a MEDKIT into the fight, in view (DropMedkit).
    // It falls out of the sky, bounces, and shows its word once it lands;
    // typing it shoots it open for +HealAmount health. An unused one is
    // taken away at the end of the wave (it is never in the scene file).

    private const float DropHeight = 9f;     // metres above the ground it falls from
    private const float DropSeconds = 0.55f;

    // True for a medkit dropped during play (destroyed, not kept, once used).
    public bool IsDrop { get; private set; }

    // Builds a medkit on the ground at 'ground' and starts its fall.
    // WaveSpawner gives it its word (Activate) when it lands: see Landed.
    public static SupplyCrate DropMedkit(Vector3 ground, Vector3 faceToward)
    {
        GameObject root = new GameObject("Medkit Drop");
        Vector3 flat = faceToward - ground;
        flat.y = 0f;
        root.transform.SetPositionAndRotation(ground,
            flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat) : Quaternion.identity);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Medkit";
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, Size * 0.5f, 0f);
        body.transform.localScale = new Vector3(Size, Size * 0.8f, Size);
        body.GetComponent<Renderer>().sharedMaterial = Palette.Unlit(new Color(0.93f, 0.95f, 0.97f));
        Destroy(body.GetComponent<Collider>()); // nothing collides with it (bullets fly to HitPoint)

        // A green cross on the top and on every side: "health" from any angle.
        Material cross = Palette.Unlit(Palette.WordCrate);
        Vector3[] faces = { Vector3.up, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
        foreach (Vector3 face in faces)
        {
            for (int bar = 0; bar < 2; bar++)
            {
                GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = "Cross";
                Destroy(plate.GetComponent<Collider>());
                plate.transform.SetParent(body.transform, false);
                plate.transform.localPosition = face * 0.505f;
                plate.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, face)
                    * Quaternion.Euler(0f, 0f, bar == 0 ? 0f : 90f);
                plate.transform.localScale = new Vector3(0.62f, 0.2f, 0.01f);
                plate.GetComponent<Renderer>().sharedMaterial = cross;
            }
        }

        SupplyCrate crate = root.AddComponent<SupplyCrate>();
        crate.kind = SupplyKind.Health;
        crate.cube = body;
        crate.IsDrop = true;
        crate.StartCoroutine(crate.Fall(body.transform));
        return crate;
    }

    // A dropped medkit's word label lives on the HUD, not under the crate.
    private void OnDestroy()
    {
        if (IsDrop && Label != null)
        {
            Destroy(Label.gameObject);
        }
    }

    // True once a dropped medkit has hit the ground (it can be given its word).
    public bool Landed { get; private set; } = true;

    private System.Collections.IEnumerator Fall(Transform body)
    {
        Landed = false;
        Vector3 rest = body.localPosition;
        for (float time = 0f; time < DropSeconds; time += Time.deltaTime)
        {
            float t = time / DropSeconds;
            body.localPosition = rest + Vector3.up * (DropHeight * (1f - t * t)); // falls faster and faster
            body.localRotation = Quaternion.Euler(0f, 220f * (1f - t), 0f);
            yield return null;
        }
        body.localPosition = rest;
        body.localRotation = Quaternion.identity;
        CameraDirector.Shake(0.08f);
        Landed = true;

        // A short squash and two little bounces, then a slow bob so it catches the eye.
        Vector3 scale = body.localScale;
        for (float time = 0f; time < 0.45f; time += Time.deltaTime)
        {
            float t = time / 0.45f;
            float bounce = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2f)) * (1f - t) * 0.35f;
            float squash = 1f - 0.25f * (1f - t) * Mathf.Abs(Mathf.Cos(t * Mathf.PI * 2f));
            body.localPosition = rest + Vector3.up * bounce;
            body.localScale = new Vector3(scale.x * (2f - squash), scale.y * squash, scale.z * (2f - squash));
            yield return null;
        }
        body.localScale = scale;
        while (body != null && !IsOpened)
        {
            body.localPosition = rest + Vector3.up * (0.08f + 0.08f * Mathf.Sin(Time.time * 3f));
            body.localRotation = Quaternion.Euler(0f, Time.time * 40f, 0f);
            yield return null;
        }
    }

    public int TypedCount { get; private set; }  // letters typed so far

    // Makes it typeable (shows its word).
    public void Activate(string word, HUD hudRef)
    {
        if (IsOpened)
        {
            return;
        }

        hud = hudRef;
        Word = word;
        TypedCount = 0;
        isActive = true;

        if (Label == null)
        {
            Label = hud.CreateWordLabel(new Vector2(0.5f, 0f)); // centred above the crate
        }
        Label.color = Kind == SupplyKind.Energy ? Palette.Energy : Palette.WordCrate;
        Label.gameObject.SetActive(true); // WaveSpawner.LayoutLabels places it and shows it
        RefreshLabel();
    }

    // Not typeable any more. Called when the player leaves the area.
    public void Deactivate()
    {
        isActive = false;
        TypedCount = 0;
        if (Label != null)
        {
            Label.gameObject.SetActive(false);
        }
    }

    // The player's bullet hit it: give the reward and remove the cube.
    private void Open()
    {
        IsOpened = true;
        isActive = false;
        if (Label != null)
        {
            Destroy(Label.gameObject);
        }
        Destroy(cube);
        if (IsDrop)
        {
            Destroy(gameObject, 0.1f); // nothing keeps a dropped medkit (lists null-check their crates)
        }

        // Analytics: what the crate gave (health is capped at full, a power at 3).
        AnalyticsEvent e = Analytics.NewEvent("crate");
        e.Add("kind", Kind.ToString().ToLowerInvariant());
        e.Add("word", Word);
        e.Add("health_before", GameManager.Instance.Health);

        string text;
        int energyGained = 0;
        if (Kind == SupplyKind.Health)
        {
            GameManager.Instance.Heal(HealAmount);
            text = "+" + HealAmount + " HEALTH";
            hud.ShowHealthGain(HealAmount);
        }
        else
        {
            // Energy stops at the cap (GameManager.MaxSkillEnergy): say what really came in.
            int before = GameManager.Instance.SkillEnergy;
            GameManager.Instance.AddSkillEnergy(EnergyAmount);
            energyGained = GameManager.Instance.SkillEnergy - before;
            text = energyGained > 0 ? "+" + energyGained + " ENERGY" : "ENERGY FULL";
        }
        hud.ShowFloatingText(transform.position + Vector3.up, text,
            Kind == SupplyKind.Energy ? Palette.Energy : Palette.WordCrate);

        e.Add("energy_gained", energyGained); // 0 for health, or when the energy was already full
        Analytics.AddPlayerState(e); // health after, charges after...
        Analytics.Send(e);
    }

    // Rebuilds the rich text: typed letters dim, the rest in the crate's colour.
    // Word is stored UPPERCASE but shown in lowercase.
    private void RefreshLabel()
    {
        string shown = Word.ToLowerInvariant();
        ColoredWord = Zombie.TypedColorTag + shown.Substring(0, TypedCount) + "</color>" + shown.Substring(TypedCount);
        Label.text = ColoredWord;
    }

    // ---- ITypingTarget ----

    public string Word { get; private set; }
    public string ColoredWord { get; private set; }
    public TMP_Text Label { get; private set; }

    public char NextLetter
    {
        get { return Word[TypedCount]; }
    }

    public bool IsWordComplete
    {
        get { return Word != null && TypedCount >= Word.Length; }
    }

    // Typeable only while its area is being fought and it has not been opened.
    public bool IsAlive
    {
        get { return isActive && !IsOpened; }
    }

    public bool IsTargeted
    {
        get { return TypedCount > 0; }
    }

    public bool IsCaseSensitive
    {
        get { return false; }
    }

    public Vector3 Position
    {
        get { return transform.position; }
    }

    public Vector3 HitPoint
    {
        get { return IsDrop && cube != null ? cube.transform.position : transform.position + Vector3.up * (Size * 0.5f); }
    }

    public Vector3 LabelAnchor
    {
        get { return transform.position + Vector3.up * (Size + LabelAboveTop); }
    }

    public void AdvanceProgress()
    {
        TypedCount += 1;
        RefreshLabel();
    }

    public void ResetProgress()
    {
        TypedCount = 0;
        if (!IsOpened)
        {
            RefreshLabel();
        }
    }

    // The player's last bullet hit it.
    public void CompleteWord()
    {
        if (IsAlive)
        {
            Open();
        }
    }
}
