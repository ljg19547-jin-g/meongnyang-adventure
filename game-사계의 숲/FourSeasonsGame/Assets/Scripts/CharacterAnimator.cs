using System.Collections.Generic;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// VARCO에서 리깅·애니메이션한 캐릭터용. 동작마다 따로 받은 GLB의 클립을 레거시 Animation 하나에 모아 재생한다.
    /// 이동/점프/공격/스킬/피격/쓰러짐 상태에 맞춰 자동으로 전환한다.
    /// </summary>
    [RequireComponent(typeof(Animation))]
    public class CharacterAnimator : MonoBehaviour
    {
        [System.Serializable] public class Entry { public string key; public AnimationClip clip; public float start; public float end; public float yawFix; }

        public Entry[] entries;
        public bool isPlayerControlled = true;
        /// <summary>골반 뼈. 클립이 몸을 옆으로 돌려 놓은 경우(예: 달리기 클립이 90° 돌아감) 여기서 바로잡는다.</summary>
        public Transform hips;
        readonly Dictionary<string, float> yawFix = new Dictionary<string, float>();

        SkinnedMeshRenderer[] bodies;
        float footShift;          // 지면에 맞추려고 모델에 더해 둔 높이
        float baseLocalY;
        bool grounded = true;

        /// <summary>애니메이션이 발을 지면 위/아래로 어긋나게 해도 가장 낮은 정점이 항상 바닥(부모의 y)에 닿도록 맞춘다.</summary>
        void SnapToGround()
        {
            if (bodies == null)
            {
                bodies = GetComponentsInChildren<SkinnedMeshRenderer>();
                baseLocalY = transform.localPosition.y;
            }
            if (!grounded || bodies.Length == 0) return;
            float low = float.MaxValue;
            foreach (var r in bodies) { if (r != null && r.enabled) low = Mathf.Min(low, r.bounds.min.y); }
            if (low == float.MaxValue) return;
            float ground = transform.parent != null ? transform.parent.position.y : 0f;
            float err = ground - low;               // +면 가라앉은 상태, -면 떠 있는 상태
            if (Mathf.Abs(err) < 0.004f) return;
            footShift = Mathf.Clamp(footShift + err * 0.6f, -0.6f, 0.6f);
            var lp = transform.localPosition;
            lp.y = baseLocalY + footShift;
            transform.localPosition = lp;
        }

        void LateUpdate()
        {
            SnapToGround();
            if (hips == null || anim == null) return;
            float fix = 0f, wsum = 0f;
            foreach (var kv in yawFix)
            {
                var st = anim[kv.Key];
                if (st == null || !st.enabled || st.weight <= 0f) continue;
                fix += kv.Value * st.weight; wsum += st.weight;
            }
            if (wsum > 1f) fix /= wsum;
            if (Mathf.Abs(fix) > 0.1f) hips.rotation = Quaternion.AngleAxis(fix, transform.up) * hips.rotation;
        }

        Animation anim;
        readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        readonly Dictionary<string, Vector2> windows = new Dictionary<string, Vector2>();
        string current;
        float oneShotUntil;
        Vector3 lastPos;
        float speedSmooth;

        void Awake()
        {
            anim = GetComponent<Animation>();
            anim.playAutomatically = false;
            if (entries == null) return;
            foreach (var e in entries)
            {
                if (e == null || e.clip == null) continue;
                var c = e.clip;
                c.legacy = true;
                bool loop = e.key == "idle" || e.key == "walk" || e.key == "run" || e.key == "talk";
                c.wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
                anim.AddClip(c, e.key);
                clips[e.key] = c;
                if (Mathf.Abs(e.yawFix) > 0.1f) yawFix[e.key] = e.yawFix;
                float en = e.end > e.start + 0.05f ? e.end : c.length;
                windows[e.key] = new Vector2(Mathf.Clamp(e.start, 0f, c.length), Mathf.Min(en, c.length));
            }
            lastPos = transform.position;
            Play("idle", 0f);
        }

        public bool Has(string key) { return clips.ContainsKey(key); }

        public float Length(string key) { return clips.TryGetValue(key, out var c) ? c.length : 0f; }

        void Play(string key, float fade)
        {
            if (!clips.ContainsKey(key)) return;
            current = key;
            anim.CrossFade(key, fade, PlayMode.StopAll);
        }

        /// <summary>한 번 재생되는 동작(공격, 스킬, 피격 등). 끝나면 이동 상태로 돌아간다.</summary>
        public void PlayOnce(string key, float speed = 1f, float fade = 0.08f, float maxSeconds = 0f)
        {
            if (!clips.TryGetValue(key, out var c)) return;
            var w = windows.TryGetValue(key, out var ww) ? ww : new Vector2(0f, c.length);
            float span = Mathf.Max(0.05f, w.y - w.x);
            // 동작 구간 전체가 maxSeconds 안에 들어가도록 필요하면 더 빠르게 재생
            if (maxSeconds > 0f) speed = Mathf.Max(speed, span / maxSeconds);
            anim[key].speed = speed;
            anim[key].time = w.x;
            oneShotUntil = Time.time + span / Mathf.Max(0.01f, speed);
            current = key;
            anim.CrossFade(key, fade, PlayMode.StopAll);
        }

        public void PlayHold(string key)   // 쓰러짐처럼 끝 자세를 유지
        {
            if (!clips.TryGetValue(key, out var c)) return;
            anim[key].speed = 1f; anim[key].time = windows.TryGetValue(key, out var w) ? w.x : 0f;
            anim[key].wrapMode = WrapMode.ClampForever;
            oneShotUntil = Time.time + 9999f;
            current = key;
            anim.CrossFade(key, 0.1f, PlayMode.StopAll);
        }

        public void ReleaseHold() { oneShotUntil = 0f; }

        /// <summary>반복 동작(대화 등)을 계속 재생. "idle"을 주면 평소 상태로 돌아간다.</summary>
        public void PlayLoop(string key)
        {
            if (!clips.ContainsKey(key)) return;
            oneShotUntil = key == "idle" ? 0f : Time.time + 9999f;
            if (current != key) Play(key, 0.25f);
        }

        /// <summary>이동 속도(m/s)와 접지 여부로 기본 동작을 고른다.</summary>
        public void Locomote(float speed, bool grounded, bool running)
        {
            this.grounded = grounded;
            if (Time.time < oneShotUntil) return;
            string want = !grounded ? "jump" : (speed > 0.3f ? (running ? "run" : "walk") : "idle");
            if (want == "jump" && !clips.ContainsKey("jump")) want = "idle";
            if (current != want)
            {
                if (want == "jump") { anim["jump"].time = windows.TryGetValue("jump", out var jw) ? jw.x : 0f; anim["jump"].speed = 1f; }
                Play(want, 0.15f);
            }
            if (current == "walk") anim["walk"].speed = Mathf.Clamp(speed / 3.2f, 0.7f, 1.6f);
            if (current == "run") anim["run"].speed = Mathf.Clamp(speed / 7.5f, 0.8f, 1.6f);
        }
    }
}
