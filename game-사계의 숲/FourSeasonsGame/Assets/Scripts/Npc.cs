using UnityEngine;

namespace FourSeasons
{
    /// <summary>말을 걸 수 있는 NPC. 가까이 가면 [F] 대화 안내, 플레이어 쪽으로 몸을 돌린다.</summary>
    public class Npc : MonoBehaviour
    {
        public string id = "guide";
        public string displayName = "세라핀";
        public string title = "별빛 광장의 길잡이";
        public float talkRadius = 3.2f;
        public Transform model;                 // 회전시킬 모델
        public CharacterAnimator anim;          // idle / talk / wave (없으면 생략)
        public string[] idleLines = { "오늘도 계절의 바람이 좋네요." };

        public static readonly System.Collections.Generic.List<Npc> All = new System.Collections.Generic.List<Npc>();
        float baseYaw; bool talking; float waveCd;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }
        void Start() { baseYaw = model != null ? model.eulerAngles.y : transform.eulerAngles.y; }

        public bool PlayerNear
        {
            get
            {
                var p = ThirdPersonController.Instance;
                if (p == null) return false;
                var d = p.transform.position - transform.position; d.y = 0;
                return d.sqrMagnitude < talkRadius * talkRadius;
            }
        }

        public void SetTalking(bool on)
        {
            talking = on;
            if (anim != null && on && anim.Has("talk")) anim.PlayLoop("talk");
            if (anim != null && !on) anim.PlayLoop("idle");
        }

        void Update()
        {
            var p = ThirdPersonController.Instance;
            if (p == null) return;
            Vector3 d = p.transform.position - transform.position; d.y = 0;
            float dist = d.magnitude;
            float want = baseYaw;
            if (dist < 9f && d.sqrMagnitude > 0.01f) want = Quaternion.LookRotation(d).eulerAngles.y;
            var t = model != null ? model : transform;
            var e = t.eulerAngles;
            e.y = Mathf.LerpAngle(e.y, want, 1f - Mathf.Exp(-4f * Time.deltaTime));
            t.eulerAngles = e;

            // 다가오면 손 흔들기
            waveCd -= Time.deltaTime;
            if (!talking && anim != null && anim.Has("wave") && dist < 7f && waveCd <= 0f)
            {
                anim.PlayOnce("wave", 1f, 0.15f);
                waveCd = 14f;
            }
            else if (anim != null && !talking) anim.Locomote(0f, true, false);
        }
    }
}
