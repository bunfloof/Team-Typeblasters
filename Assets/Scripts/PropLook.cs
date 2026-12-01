// PropLook.cs
// ---------------------------------------------------------------------------
// The sci-fi look of the props, in the same language as the enemies (dark
// shell, a glowing SLIT, a small blinking light on top):
//
//   ENERGY CRATE   a graphite power cell in a gunmetal frame, with a glowing
//                  teal slit on every side and a teal light on top.
//                  While lit it also GLOWS a little (soft halos and a small
//                  coloured light; health crates too).
//   HEALTH CRATE   the same cell with a green cross on every side.
//   BARREL         a dark red fuel canister with gunmetal bands, a glowing
//                  red-orange fuel slit on every side and a red warning
//                  light on top.
//
// The props are POWERED DOWN (slits dim, light off) until their fight starts
// and they get a word (Activate); then the slits glow and the light blinks,
// so "lit = can be typed". Everything is built from Unity primitives under
// the prop's own cube / cylinder, without colliders (Shapes.Block), so the
// prop's collider and size are exactly as before, and everything goes away
// with the cube / cylinder when the prop is opened or explodes.
//
//   PropLook.Lights lights = PropLook.DressCrate(cube, health);   // Awake
//   PropLook.Animate(lights, isActive);                             // Update
// ---------------------------------------------------------------------------
using System.Collections.Generic;
using UnityEngine;

public static class PropLook
{
    private static readonly Color Graphite = new Color(0.10f, 0.11f, 0.14f);
    private static readonly Color Gunmetal = new Color(0.30f, 0.32f, 0.37f);
    private static readonly Color BarrelShell = new Color(0.40f, 0.07f, 0.06f);
    private static readonly Color FuelGlow = new Color(1.00f, 0.38f, 0.16f);

    private const float DimShare = 0.28f;      // a powered-down slit keeps this much of its colour
    private const float BlinkPerSecond = 1.4f;

    // The glowing parts of one prop and how to light them.
    public sealed class Lights
    {
        public readonly List<Renderer> Slits = new List<Renderer>();
        public Renderer Beacon;
        public readonly List<Renderer> Halos = new List<Renderer>(); // soft glow around the marks (crates), shown while lit
        public Light Glow;                                           // a small light that tints the ground and the frame (crates)
        public Material On, Dim;
        public float Phase;                      // so props do not blink in step
        public bool? Shown;                      // the state drawn last (null = not yet)
    }

    // ---- Crates (cube space: -0.5..0.5 on every axis) ----

    public static Lights DressCrate(GameObject cube, bool health)
    {
        Color glow = health ? Palette.WordCrate : Palette.Energy;
        Lights lights = NewLights(glow, cube);
        Transform t = cube.transform;
        cube.GetComponent<Renderer>().sharedMaterial = Palette.Lit(Graphite);

        // The frame: four corner posts and a plate top and bottom.
        Material metal = Palette.Lit(Gunmetal);
        for (int x = -1; x <= 1; x += 2)
        {
            for (int z = -1; z <= 1; z += 2)
            {
                Shapes.Block(PrimitiveType.Cube, "Post", t, new Vector3(x * 0.47f, 0f, z * 0.47f), new Vector3(0.1f, 1.02f, 0.1f), metal);
            }
        }
        Shapes.Block(PrimitiveType.Cube, "Lid", t, new Vector3(0f, 0.5f, 0f), new Vector3(1.04f, 0.07f, 1.04f), metal);
        Shapes.Block(PrimitiveType.Cube, "Base", t, new Vector3(0f, -0.5f, 0f), new Vector3(1.04f, 0.07f, 1.04f), metal);

        // A glowing mark on each side: a slit (energy) or a cross (health).
        for (int side = 0; side < 4; side++)
        {
            Quaternion turn = Quaternion.Euler(0f, side * 90f, 0f);
            Vector3 face = turn * new Vector3(0f, 0f, 0.505f);
            Vector3 angles = new Vector3(0f, side * 90f, 0f);
            if (health)
            {
                lights.Slits.Add(Mark(t, "Cross", face, new Vector3(0.13f, 0.5f, 0.02f), angles, lights.Dim));
                lights.Slits.Add(Mark(t, "Cross", face, new Vector3(0.5f, 0.13f, 0.02f), angles, lights.Dim));
            }
            else
            {
                lights.Slits.Add(Mark(t, "Slit", face, new Vector3(0.12f, 0.62f, 0.02f), angles, lights.Dim));
            }
        }

        // The light on the lid.
        lights.Beacon = Mark(t, "Beacon", new Vector3(0f, 0.57f, 0f), new Vector3(0.2f, 0.07f, 0.2f), Vector3.zero, lights.On);

        // A LITTLE GLOW while it can be typed: a soft halo over each mark and a
        // small coloured light (no bloom in this game: the glow is faked).
        Material halo = HaloMaterial(glow);
        for (int side = 0; side < 4; side++)
        {
            Vector3 face = Quaternion.Euler(0f, side * 90f, 0f) * new Vector3(0f, 0f, 0.53f);
            Vector3 size = health ? new Vector3(0.95f, 0.95f, 1f) : new Vector3(0.55f, 1.05f, 1f);
            GameObject quad = Shapes.Block(PrimitiveType.Quad, "Halo", t, face, size, halo, new Vector3(0f, side * 90f + 180f, 0f));
            Renderer r = quad.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled = false;
            lights.Halos.Add(r);
        }
        GameObject lamp = new GameObject("Glow Light");
        lamp.transform.SetParent(t, false);
        lamp.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        lights.Glow = lamp.AddComponent<Light>();
        lights.Glow.type = LightType.Point;
        lights.Glow.color = glow;
        lights.Glow.range = GlowRange;
        lights.Glow.intensity = GlowIntensity;
        lights.Glow.shadows = LightShadows.None;
        lights.Glow.enabled = false;
        return lights;
    }

    // ---- Barrels (cylinder space: radius 0.5, height -1..1) ----

    public static Lights DressBarrel(GameObject cylinder)
    {
        Lights lights = NewLights(FuelGlow, cylinder);
        Transform t = cylinder.transform;
        cylinder.GetComponent<Renderer>().sharedMaterial = Palette.Lit(BarrelShell);

        Material metal = Palette.Lit(Gunmetal);
        foreach (float y in new[] { -0.78f, 0.78f })
        {
            Shapes.Block(PrimitiveType.Cylinder, "Band", t, new Vector3(0f, y, 0f), new Vector3(1.07f, 0.07f, 1.07f), metal);
        }
        Shapes.Block(PrimitiveType.Cylinder, "Cap", t, new Vector3(0f, 1.01f, 0f), new Vector3(0.78f, 0.03f, 0.78f), metal);
        Shapes.Block(PrimitiveType.Cylinder, "Valve", t, new Vector3(0.2f, 1.08f, 0.1f), new Vector3(0.16f, 0.07f, 0.16f), metal);

        // A glowing fuel slit on four sides, between the bands.
        for (int side = 0; side < 4; side++)
        {
            Quaternion turn = Quaternion.Euler(0f, side * 90f + 45f, 0f);
            lights.Slits.Add(Mark(t, "Fuel Slit", turn * new Vector3(0f, 0f, 0.5f), new Vector3(0.13f, 1.05f, 0.04f),
                new Vector3(0f, side * 90f + 45f, 0f), lights.Dim));
        }

        // The warning light on the cap.
        lights.Beacon = Mark(t, "Warning Light", new Vector3(-0.15f, 1.1f, -0.1f), new Vector3(0.16f, 0.1f, 0.16f), Vector3.zero, lights.On);
        return lights;
    }

    // ---- Every frame ----

    // Lit while the prop can be typed (slits bright, light blinking), dim and
    // dark while it waits for its fight.
    public static void Animate(Lights lights, bool active)
    {
        if (lights == null)
        {
            return;
        }
        if (lights.Shown != active)
        {
            lights.Shown = active;
            Material slit = active ? lights.On : lights.Dim;
            foreach (Renderer r in lights.Slits)
            {
                if (r != null)
                {
                    r.sharedMaterial = slit;
                }
            }
            foreach (Renderer r in lights.Halos)
            {
                if (r != null)
                {
                    r.enabled = active;
                }
            }
        }
        if (lights.Beacon != null)
        {
            lights.Beacon.enabled = active && Mathf.Repeat(Time.time * BlinkPerSecond + lights.Phase, 1f) < 0.55f;
        }
        if (lights.Glow != null)
        {
            // A slow, gentle breathing, so it reads as a glow and not a lamp.
            lights.Glow.enabled = active;
            lights.Glow.intensity = GlowIntensity * (0.8f + 0.2f * Mathf.Sin((Time.time + lights.Phase * 3f) * 2.4f));
        }
    }

    // ---- Helpers ----

    private const float GlowRange = 2.4f;      // metres
    private const float GlowIntensity = 1.6f;
    private const float HaloAlpha = 0.42f;

    // A see-through soft spot (bright middle fading to nothing at the edges)
    // in the glow's colour. Sprites/Default: always in the build, no culling.
    private static readonly Dictionary<Color, Material> haloMaterials = new Dictionary<Color, Material>();
    private static Texture2D haloTexture;

    private static Material HaloMaterial(Color glow)
    {
        Material material;
        if (haloMaterials.TryGetValue(glow, out material) && material != null)
        {
            return material;
        }
        if (haloTexture == null)
        {
            const int size = 64;
            haloTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            haloTexture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float a = (1f - u * u) * (1f - v * v);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
                }
            }
            haloTexture.SetPixels32(pixels);
            haloTexture.Apply(false, true);
        }
        material = new Material(Shader.Find("Sprites/Default"));
        material.mainTexture = haloTexture;
        material.color = new Color(glow.r, glow.g, glow.b, HaloAlpha);
        material.renderQueue = 3000;
        haloMaterials[glow] = material;
        return material;
    }

    private static Lights NewLights(Color glow, GameObject prop)
    {
        Lights lights = new Lights();
        lights.On = Palette.Unlit(glow);
        lights.Dim = Palette.Unlit(Color.Lerp(Graphite, glow, DimShare));
        Vector3 p = prop.transform.position;
        lights.Phase = Mathf.Repeat(p.x * 0.37f + p.z * 0.61f, 1f);
        return lights;
    }

    private static Renderer Mark(Transform parent, string name, Vector3 position, Vector3 size, Vector3 angles, Material material)
    {
        return Shapes.Block(PrimitiveType.Cube, name, parent, position, size, material, angles).GetComponent<Renderer>();
    }
}
