using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// The knockout effects, one prefab per knockout cosmetic: what bursts over a fighter who
    /// has just been put on the floor, in the winner's choice. Built from the flat particle
    /// shapes docs/refs/knockout_fx_art.py draws (and the materials beside them), sized for
    /// the 0.91 m fighter, and kept short: two seconds at most, so it is over before the next
    /// round's countdown.
    ///
    /// The prefab is named after the cosmetic: knockout.embers is KO_embers.
    /// </summary>
    public static class KnockoutFxBuilder
    {
        public const string Dir = "Assets/_Game/Effects/Knockouts";

        [MenuItem("Tools/Gulag Runners/Build the knockout effects")]
        public static void Menu()
        {
            Dictionary<string, GameObject> made = Build();
            Debug.Log($"Knockout effects: {made.Count} prefabs in {Dir}");
        }

        /// <summary>Builds every knockout prefab. Keyed by cosmetic id.</summary>
        public static Dictionary<string, GameObject> Build()
        {
            Dictionary<string, GameObject> made = new Dictionary<string, GameObject>();
            void Put(string id, GameObject root)
            {
                string path = $"{Dir}/KO_{id.Substring("knockout.".Length)}.prefab";
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
                if (saved != null) made[id] = saved;
            }

            Put("knockout.default", Plain());
            Put("knockout.dust", Dust());
            Put("knockout.embers", Embers());
            Put("knockout.flood", Flood());
            Put("knockout.stars", Stars());
            Put("knockout.feathers", Feathers());
            Put("knockout.snow", Snow());
            Put("knockout.papers", Papers());
            Put("knockout.lightsout", LightsOut());
            Put("knockout.coins", Coins());
            AssetDatabase.SaveAssets();
            return made;
        }

        // ------------------------------------------------------------------ the ten

        static GameObject Plain()
        {
            GameObject root = Root("KO_default");
            ParticleSystem p = Burst(root, "Thud", "puff", 9, L(0.3f, 0.5f), L(0.6f, 1.5f), L(0.14f, 0.26f),
                                     C(0.78f, 0.74f, 0.66f, 0.8f), C(0.64f, 0.6f, 0.53f, 0.7f), -0.05f);
            Flat(p, -0.42f);
            Grow(p, 1.7f);
            return root;
        }

        static GameObject Dust()
        {
            GameObject root = Root("KO_dust");
            ParticleSystem p = Burst(root, "Cloud", "puff", 22, L(0.6f, 1.0f), L(0.8f, 2.2f), L(0.22f, 0.42f),
                                     C(0.80f, 0.70f, 0.55f, 0.85f), C(0.66f, 0.56f, 0.44f, 0.8f), -0.04f);
            Flat(p, -0.42f);
            Grow(p, 1.9f);
            Drag(p, 0.18f);
            ParticleSystem g = Burst(root, "Grit", "spark", 10, L(0.25f, 0.45f), L(2.2f, 3.8f), L(0.03f, 0.06f),
                                     C(0.84f, 0.77f, 0.64f, 1f), C(0.62f, 0.56f, 0.46f, 1f), 1.5f);
            Up(g, 55f, -0.35f);
            return root;
        }

        static GameObject Embers()
        {
            GameObject root = Root("KO_embers");
            ParticleSystem f = Burst(root, "Flames", "flame", 16, L(0.45f, 0.8f), L(0.6f, 1.5f), L(0.1f, 0.2f),
                                     C(0.95f, 0.42f, 0.14f, 1f), C(1f, 0.72f, 0.22f, 1f), -0.35f);
            Ball(f, 0.18f);
            Shrink(f);
            ParticleSystem s = Burst(root, "Embers", "spark", 26, L(0.7f, 1.3f), L(1.0f, 2.6f), L(0.03f, 0.06f),
                                     C(1f, 0.82f, 0.3f, 1f), C(1f, 0.5f, 0.15f, 1f), -0.2f);
            Ball(s, 0.2f);
            Noise(s, 0.6f, 1.2f);
            return root;
        }

        static GameObject Flood()
        {
            GameObject root = Root("KO_flood");
            ParticleSystem d = Burst(root, "Splash", "drop", 40, L(0.6f, 1.0f), L(2.0f, 3.6f), L(0.07f, 0.13f),
                                     C(0.30f, 0.62f, 0.90f, 1f), C(0.55f, 0.80f, 1f, 1f), 1.6f);
            Up(d, 35f, -0.3f);
            ParticleSystem w = Burst(root, "Spray", "puff", 10, L(0.4f, 0.7f), L(0.5f, 1.3f), L(0.2f, 0.34f),
                                     C(0.85f, 0.93f, 1f, 0.7f), C(0.6f, 0.8f, 0.95f, 0.6f), -0.02f);
            Flat(w, -0.42f);
            Grow(w, 1.6f);
            return root;
        }

        static GameObject Stars()
        {
            GameObject root = Root("KO_stars");
            ParticleSystem s = Burst(root, "Circling", "star", 6, L(1.3f, 1.6f), L(0f, 0f), L(0.12f, 0.17f),
                                     C(0.95f, 0.76f, 0.31f, 1f), C(1f, 0.9f, 0.5f, 1f), 0f);
            Orbit(s, 0.26f, 5f, 0.05f);
            ParticleSystem p = Burst(root, "Pop", "spark", 10, L(0.25f, 0.4f), L(1.4f, 2.4f), L(0.04f, 0.07f),
                                     C(1f, 1f, 0.9f, 1f), C(1f, 0.85f, 0.4f, 1f), 0f);
            Ball(p, 0.1f);
            return root;
        }

        static GameObject Feathers()
        {
            GameObject root = Root("KO_feathers");
            ParticleSystem f = Burst(root, "Feathers", "feather", 22, L(1.4f, 2.0f), L(1.0f, 2.2f), L(0.1f, 0.17f),
                                     C(1f, 1f, 1f, 1f), C(0.93f, 0.9f, 0.84f, 1f), 0.12f);
            Ball(f, 0.15f);
            Drag(f, 0.2f);
            Noise(f, 0.5f, 0.7f);
            Spin(f, 3f);
            return root;
        }

        static GameObject Snow()
        {
            GameObject root = Root("KO_snow");
            ParticleSystem f = Burst(root, "Flakes", "flake", 40, L(1.2f, 1.9f), L(0.8f, 2.0f), L(0.05f, 0.1f),
                                     C(1f, 1f, 1f, 1f), C(0.8f, 0.92f, 1f, 1f), 0.08f);
            Ball(f, 0.3f);
            Drag(f, 0.15f);
            Noise(f, 0.3f, 0.8f);
            Spin(f, 2f);
            ParticleSystem p = Burst(root, "Breath", "puff", 8, L(0.5f, 0.8f), L(0.4f, 1.0f), L(0.24f, 0.4f),
                                     C(0.92f, 0.96f, 1f, 0.6f), C(0.8f, 0.9f, 1f, 0.5f), -0.02f);
            Ball(p, 0.12f);
            Grow(p, 1.6f);
            return root;
        }

        static GameObject Papers()
        {
            GameObject root = Root("KO_papers");
            ParticleSystem p = Burst(root, "Papers", "paper", 18, L(1.4f, 2.0f), L(1.4f, 2.6f), L(0.1f, 0.16f),
                                     C(1f, 1f, 1f, 1f), C(0.95f, 0.93f, 0.88f, 1f), 0.15f);
            Up(p, 50f, 0f);
            Drag(p, 0.22f);
            Noise(p, 0.6f, 0.6f);
            Spin(p, 4f);
            return root;
        }

        static GameObject LightsOut()
        {
            GameObject root = Root("KO_lightsout");
            ParticleSystem d = Burst(root, "Dark", "puff", 18, L(0.7f, 1.1f), L(0.5f, 1.4f), L(0.3f, 0.52f),
                                     C(0.10f, 0.10f, 0.12f, 0.92f), C(0.2f, 0.2f, 0.24f, 0.85f), -0.03f);
            Ball(d, 0.15f);
            Grow(d, 1.6f);
            Drag(d, 0.2f);
            ParticleSystem s = Burst(root, "Out", "star", 5, L(0.9f, 1.2f), L(0f, 0f), L(0.07f, 0.11f),
                                     C(0.95f, 0.95f, 1f, 1f), C(0.8f, 0.85f, 1f, 1f), 0f);
            Orbit(s, 0.2f, 6f, 0.12f);
            return root;
        }

        static GameObject Coins()
        {
            GameObject root = Root("KO_coins");
            ParticleSystem c = Burst(root, "Coins", "coin", 24, L(0.9f, 1.3f), L(2.2f, 3.6f), L(0.07f, 0.11f),
                                     C(1f, 1f, 1f, 1f), C(1f, 0.95f, 0.85f, 1f), 1.4f);
            Up(c, 40f, -0.2f);
            Spin(c, 6f);
            ParticleSystem s = Burst(root, "Glint", "spark", 10, L(0.3f, 0.5f), L(1.2f, 2.2f), L(0.04f, 0.07f),
                                     C(1f, 0.9f, 0.5f, 1f), C(1f, 0.8f, 0.3f, 1f), 0f);
            Ball(s, 0.12f);
            return root;
        }

        // ------------------------------------------------------------------ the parts

        static ParticleSystem.MinMaxCurve L(float a, float b) => new ParticleSystem.MinMaxCurve(a, b);
        static Color C(float r, float g, float b, float a) => new Color(r, g, b, a);

        /// <summary>The root: silent, so playing it plays its layers and nothing else.</summary>
        static GameObject Root(string name)
        {
            GameObject root = new GameObject(name);
            ParticleSystem lead = root.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = lead.main;
            main.duration = 2f;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 1;
            ParticleSystem.EmissionModule silent = lead.emission;
            silent.enabled = false;
            ParticleSystem.ShapeModule shape = lead.shape;
            shape.enabled = false;
            lead.GetComponent<ParticleSystemRenderer>().enabled = false;
            return root;
        }

        /// <summary>One layer: a single burst of one shape, fading out over its last third.</summary>
        static ParticleSystem Burst(GameObject root, string name, string shape, int count,
                                    ParticleSystem.MinMaxCurve life, ParticleSystem.MinMaxCurve speed,
                                    ParticleSystem.MinMaxCurve size, Color a, Color b, float gravity)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.duration = 2f;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = Mathf.Max(count, 8);
            main.startLifetime = life;
            main.startSpeed = speed;
            main.startSize = size;
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.1f;

            Gradient fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(fade);

            Spin(ps, 1.2f);

            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/fx_{shape}.mat");
            if (mat == null) Debug.LogWarning($"Knockout effects: no {Dir}/fx_{shape}.mat -- run docs/refs/knockout_fx_art.py");
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = -10f;              // in front of the body it is over
            return ps;
        }

        /// <summary>Along the floor, from the feet: a cone laid nearly flat.</summary>
        static void Flat(ParticleSystem ps, float y)
        {
            ps.transform.localPosition = new Vector3(0f, y, 0f);
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 84f;
            sh.radius = 0.14f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
        }

        /// <summary>Thrown upward in a cone.</summary>
        static void Up(ParticleSystem ps, float angle, float y)
        {
            ps.transform.localPosition = new Vector3(0f, y, 0f);
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = angle;
            sh.radius = 0.08f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
        }

        static void Ball(ParticleSystem ps, float radius)
        {
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;
        }

        /// <summary>Round the head, in a flat ring: the cartoon dizzy.</summary>
        static void Orbit(ParticleSystem ps, float radius, float turn, float y)
        {
            ps.transform.localPosition = new Vector3(0f, y, 0f);
            ParticleSystem.MainModule main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = radius;
            sh.radiusThickness = 0f;
            sh.rotation = new Vector3(90f, 0f, 0f);
            ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            v.orbitalY = new ParticleSystem.MinMaxCurve(turn);
            v.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
            v.x = new ParticleSystem.MinMaxCurve(0f);
            v.y = new ParticleSystem.MinMaxCurve(0f);
            v.z = new ParticleSystem.MinMaxCurve(0f);
        }

        static void Grow(ParticleSystem ps, float end)
        {
            ParticleSystem.SizeOverLifetimeModule s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, end));
        }

        static void Shrink(ParticleSystem ps)
        {
            ParticleSystem.SizeOverLifetimeModule s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        }

        static void Drag(ParticleSystem ps, float dampen)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule d = ps.limitVelocityOverLifetime;
            d.enabled = true;
            d.dampen = dampen;
            d.limit = new ParticleSystem.MinMaxCurve(0.5f);
        }

        static void Noise(ParticleSystem ps, float strength, float frequency)
        {
            ParticleSystem.NoiseModule n = ps.noise;
            n.enabled = true;
            n.strength = new ParticleSystem.MinMaxCurve(strength);
            n.frequency = frequency;
            n.scrollSpeed = 0.4f;
        }

        static void Spin(ParticleSystem ps, float most)
        {
            ParticleSystem.RotationOverLifetimeModule spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-most, most);
        }
    }
}
