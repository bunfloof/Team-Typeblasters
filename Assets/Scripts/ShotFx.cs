// ShotFx.cs
// ---------------------------------------------------------------------------
// The look of the player's shots (Bullet), in the game's sci-fi style, and
// how it changes with the powers:
//
//   NORMAL   a small bright energy bolt (white core, cyan glow) with a thin
//            trail that fades out behind it.
//   FRENZY   the same bolt, hot orange-red (while Powers.IsFrenzy).
//   FREEZE   the same bolt, icy blue-white (while Powers.IsFrozen).
//   FINAL    the word's last letter: a bigger, brighter bolt with a longer
//            trail; on impact a flash and a burst of sparks.
//   ROCKET   the RPG: a gunmetal rocket with a red nose, a flickering flame
//            at its tail, a short fire trail and a long smoke trail.
//
// Every letter still fires exactly one shot and hits exactly as before
// (Bullet does the flying and the hits); this only builds what is seen.
// Nothing here has a collider. Trails use one shared see-through material.
//
//   ShotFx.Look look = ShotFx.Pick(finalShot, rocket);
//   ShotFx.Build(bulletObject, look, size);     // under the bullet
//   ShotFx.Impact(position, look);              // where it hits
// ---------------------------------------------------------------------------
using UnityEngine;

public static class ShotFx
{
    public enum Look { Normal, Frenzy, Freeze, Rocket }

    private static readonly Color NormalGlow = new Color(0.4f, 0.92f, 1f);
    private static readonly Color FrenzyGlow = new Color(1f, 0.42f, 0.16f);
    private static readonly Color FreezeGlow = new Color(0.7f, 0.88f, 1f);
    private static readonly Color FireColor = new Color(1f, 0.62f, 0.18f);
    private static readonly Color SmokeColor = new Color(0.55f, 0.57f, 0.6f);
    private static readonly Color RocketBody = new Color(0.32f, 0.34f, 0.38f);
    private static readonly Color RocketNose = new Color(0.85f, 0.2f, 0.14f);

    private static Material trailMaterial;

    public static Look Pick(bool rocket)
    {
        if (rocket) return Look.Rocket;
        if (Powers.IsFrenzy) return Look.Frenzy;
        if (Powers.IsFrozen) return Look.Freeze;
        return Look.Normal;
    }

    public static Color GlowOf(Look look)
    {
        switch (look)
        {
            case Look.Frenzy: return FrenzyGlow;
            case Look.Freeze: return FreezeGlow;
            case Look.Rocket: return FireColor;
            default: return NormalGlow;
        }
    }

    // Builds what the bullet looks like, as children of 'bullet' (which flies
    // and turns to face where it goes: its forward is the flight direction).
    // Returns the flame (rocket) to flicker, or null.
    public static Transform Build(GameObject bullet, Look look, bool finalShot)
    {
        Transform t = bullet.transform;
        if (look == Look.Rocket)
        {
            return BuildRocket(t);
        }

        Color glow = GlowOf(look);
        float size = finalShot ? 0.14f : 0.07f;
        // A white-hot core inside a coloured, slightly longer glow.
        Shapes.Block(PrimitiveType.Sphere, "Core", t, new Vector3(0f, 0f, size * 0.75f), new Vector3(size * 0.6f, size * 0.6f, size * 1.4f),
            Palette.Unlit(Color.Lerp(Color.white, glow, 0.25f)));
        Shapes.Block(PrimitiveType.Sphere, "Glow", t, new Vector3(0f, 0f, -size * 0.3f), new Vector3(size, size, size * 2.6f),
            Palette.Unlit(glow));

        AddTrail(bullet, finalShot ? 0.12f : 0.07f, size * 0.9f, glow, 0.85f);
        return null;
    }

    private static Transform BuildRocket(Transform t)
    {
        // Along the flight direction (local +Z): body, nose in front, fins and flame behind.
        Material body = Palette.Lit(RocketBody);
        Shapes.Block(PrimitiveType.Cylinder, "Body", t, Vector3.zero, new Vector3(0.13f, 0.2f, 0.13f), body, new Vector3(90f, 0f, 0f));
        Shapes.Block(PrimitiveType.Sphere, "Nose", t, new Vector3(0f, 0f, 0.2f), new Vector3(0.13f, 0.13f, 0.2f), Palette.Lit(RocketNose));
        Shapes.Block(PrimitiveType.Cylinder, "Band", t, new Vector3(0f, 0f, 0.08f), new Vector3(0.14f, 0.015f, 0.14f),
            Palette.Unlit(FireColor), new Vector3(90f, 0f, 0f));
        for (int i = 0; i < 4; i++)
        {
            Shapes.Block(PrimitiveType.Cube, "Fin", t, Quaternion.Euler(0f, 0f, i * 90f) * new Vector3(0.09f, 0f, -0.16f),
                new Vector3(0.07f, 0.012f, 0.1f), body, new Vector3(0f, 0f, i * 90f));
        }
        Transform flame = Shapes.Block(PrimitiveType.Sphere, "Flame", t, new Vector3(0f, 0f, -0.3f),
            new Vector3(0.11f, 0.11f, 0.26f), Palette.Unlit(new Color(1f, 0.85f, 0.4f))).transform;

        // A short fire trail and a long, wide, fading smoke trail.
        GameObject smokeHolder = new GameObject("Smoke");
        smokeHolder.transform.SetParent(t, false);
        smokeHolder.transform.localPosition = new Vector3(0f, 0f, -0.32f);
        AddTrail(smokeHolder, 0.6f, 0.13f, SmokeColor, 0.4f, 0.8f);
        GameObject fireHolder = new GameObject("Fire");
        fireHolder.transform.SetParent(t, false);
        fireHolder.transform.localPosition = new Vector3(0f, 0f, -0.32f);
        AddTrail(fireHolder, 0.16f, 0.14f, FireColor, 0.95f);
        return flame;
    }

    // The flame at a rocket's tail flickers.
    public static void Flicker(Transform flame)
    {
        if (flame == null) return;
        float f = 0.8f + 0.35f * Mathf.PerlinNoise(Time.time * 25f, flame.GetInstanceID() * 0.01f);
        flame.localScale = new Vector3(0.11f * f, 0.11f * f, 0.26f * (0.7f + 0.6f * f));
    }

    // A trail from 'width' to nothing, in 'color' fading to transparent.
    // endWidthShare > 0 makes it widen instead (smoke).
    private static void AddTrail(GameObject holder, float seconds, float width, Color color, float alpha, float endWidthShare = 0f)
    {
        TrailRenderer trail = holder.AddComponent<TrailRenderer>();
        trail.emitting = false; // switched on once the shot is clear of the camera (TrailStart)
        if (holder.GetComponentInParent<TrailStart>() == null)
        {
            holder.transform.root.gameObject.AddComponent<TrailStart>();
        }
        trail.time = seconds;
        trail.minVertexDistance = 0.05f;
        trail.widthCurve = endWidthShare > 0f
            ? new AnimationCurve(new Keyframe(0f, width * 0.4f), new Keyframe(1f, width * (1f + endWidthShare)))
            : new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, 0f));
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.Lerp(Color.white, color, 0.5f), 0f), new GradientColorKey(color, 0.35f), new GradientColorKey(color, 1f) },
            new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha * 0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = gradient;
        trail.sharedMaterial = TrailMaterial();
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.numCapVertices = 2;
    }

    private static Material TrailMaterial()
    {
        if (trailMaterial == null)
        {
            // Sprites/Default: always in the build, uses the trail's colours and their transparency.
            trailMaterial = new Material(Shader.Find("Sprites/Default"));
            trailMaterial.renderQueue = 3000;
        }
        return trailMaterial;
    }

    // Trails start only once the shot is a little way from the camera: right in
    // front of the lens even a thin trail would fill half the screen.
    public class TrailStart : MonoBehaviour
    {
        private const float ClearDistance = 1.2f; // metres
        private Vector3 start;
        private bool started;

        private void Start()
        {
            start = transform.position;
        }

        private void Update()
        {
            if (started || (transform.position - start).sqrMagnitude < ClearDistance * ClearDistance)
            {
                return;
            }
            started = true;
            foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>())
            {
                trail.Clear();
                trail.emitting = true;
            }
            enabled = false;
        }
    }

    // ---- Impact ----

    // Where a shot lands: a quick flash, and (for a final shot) a burst of
    // sparks. A rocket's own blast (Explosion) is drawn by the explosion.
    public static void Impact(Vector3 position, Look look, bool finalShot)
    {
        if (look == Look.Rocket)
        {
            return;
        }
        Color glow = GlowOf(look);
        GameObject holder = new GameObject("Shot Impact");
        holder.transform.position = position;
        ImpactFx fx = holder.AddComponent<ImpactFx>();
        fx.Begin(glow, finalShot);
    }

    // A tiny effect that plays once and destroys itself.
    public class ImpactFx : MonoBehaviour
    {
        private const float Seconds = 0.18f;
        private Transform flash;
        private Transform[] sparks;
        private Vector3[] velocities;
        private float flashSize, age;

        public void Begin(Color glow, bool big)
        {
            flashSize = big ? 0.5f : 0.18f;
            flash = Shapes.Block(PrimitiveType.Sphere, "Flash", transform, Vector3.zero, Vector3.one * flashSize * 0.3f,
                Palette.Unlit(Color.Lerp(Color.white, glow, 0.35f))).transform;
            int count = big ? 7 : 3;
            sparks = new Transform[count];
            velocities = new Vector3[count];
            Material spark = Palette.Unlit(glow);
            for (int i = 0; i < count; i++)
            {
                sparks[i] = Shapes.Block(PrimitiveType.Cube, "Spark", transform, Vector3.zero, Vector3.one * (big ? 0.05f : 0.035f), spark).transform;
                velocities[i] = Random.onUnitSphere * Random.Range(2f, big ? 5f : 3f);
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / Seconds);
            if (k >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            // The flash swells then shrinks away; the sparks fly out and shrink.
            float swell = Mathf.Sin(k * Mathf.PI);
            flash.localScale = Vector3.one * flashSize * (0.3f + 0.9f * swell);
            for (int i = 0; i < sparks.Length; i++)
            {
                sparks[i].localPosition += velocities[i] * Time.deltaTime;
                sparks[i].localScale = Vector3.one * Mathf.Lerp(sparks[i].localScale.x, 0f, k);
            }
        }
    }
}
