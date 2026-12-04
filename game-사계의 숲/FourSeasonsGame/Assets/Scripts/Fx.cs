using UnityEngine;

namespace FourSeasons
{
    /// <summary>전투 이펙트(링, 파티클 버스트, 번쩍임)를 런타임에 만든다. 별도 에셋 불필요.</summary>
    public static class Fx
    {
        public static readonly Color[] SeasonColors =
        {
            new Color(1f, 0.55f, 0.78f), new Color(0.35f, 0.8f, 1f), new Color(1f, 0.55f, 0.15f), new Color(0.7f, 0.92f, 1f)
        };

        static Material mat;
        static Texture2D soft;

        static Material Mat()
        {
            if (mat != null) return mat;
            soft = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 16f;
                    float a = Mathf.Clamp01(1f - d); a *= a;
                    soft.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            soft.Apply();
            mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = soft };
            return mat;
        }

        public static void Ring(Vector3 center, float radius, Color c, float duration = 0.5f, float width = 0.22f, float startFrac = 0.15f)
        {
            var go = new GameObject("FxRing");
            go.transform.position = center;
            var r = go.AddComponent<RingFx>();
            r.Init(radius, c, duration, width, startFrac, Mat());
        }

        public static void Burst(Vector3 pos, Color c, int count = 20, float speed = 4f, float size = 0.25f, float gravity = 0.3f)
        {
            var go = new GameObject("FxBurst");
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = c;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = 0;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.3f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.material = Mat();
            ps.Play();
        }

        public static void Flash(Vector3 pos, Color c, float intensity = 4f, float range = 8f, float duration = 0.4f)
        {
            var go = new GameObject("FxFlash");
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity;
            go.AddComponent<LightFade>().duration = duration;
        }

        class RingFx : MonoBehaviour
        {
            LineRenderer lr; float radius, dur, t, startFrac; Color col;
            const int N = 48;
            public void Init(float r, Color c, float d, float w, float sf, Material m)
            {
                radius = r; col = c; dur = d; startFrac = sf;
                lr = gameObject.AddComponent<LineRenderer>();
                lr.useWorldSpace = false; lr.loop = true; lr.positionCount = N;
                lr.widthMultiplier = w; lr.material = m;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Step(0f);
            }
            void Step(float k)
            {
                float rr = Mathf.Lerp(radius * startFrac, radius, 1f - (1f - k) * (1f - k));
                for (int i = 0; i < N; i++)
                {
                    float a = i * Mathf.PI * 2f / N;
                    lr.SetPosition(i, new Vector3(Mathf.Cos(a) * rr, 0.15f, Mathf.Sin(a) * rr));
                }
                var cc = col; cc.a = 1f - k;
                lr.startColor = cc; lr.endColor = cc;
            }
            void Update()
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                Step(k);
                if (k >= 1f) Destroy(gameObject);
            }
        }

        class LightFade : MonoBehaviour
        {
            public float duration = 0.4f; float t; Light l; float i0;
            void Start() { l = GetComponent<Light>(); i0 = l.intensity; }
            void Update()
            {
                t += Time.deltaTime;
                if (l != null) l.intensity = i0 * Mathf.Clamp01(1f - t / duration);
                if (t >= duration) Destroy(gameObject);
            }
        }
    }
}
