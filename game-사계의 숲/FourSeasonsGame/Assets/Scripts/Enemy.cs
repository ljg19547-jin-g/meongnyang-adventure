using System.Collections.Generic;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>계절 몬스터(일반/수호자 보스). 추격 → 예고 동작 → 공격. 서리에 맞으면 느려진다.</summary>
    public class Enemy : MonoBehaviour
    {
        public static readonly List<Enemy> All = new List<Enemy>();

        public int season;
        public int tier;               // 0~2: 사냥터 단계(보스는 3)
        public int level;              // 계절*3 + 단계 (난이도 지표)
        public bool boss;
        public string displayName = "몬스터";
        public float maxHp = 40f, speed = 3f, damage = 8f;
        public float attackRange = 1.8f, aggroRange = 8f, leash = 16f, radius = 0.7f;
        public float windup = 0.55f, attackCooldown = 1.4f;
        public Transform body;

        public float Hp { get; private set; }
        public bool Dead { get; private set; }
        public bool Aggro { get; private set; }
        public Vector3 Home { get; private set; }
        public float HeadHeight = 1.6f;

        float cd, windupT, freezeT, flashT;
        Vector3 knock;
        int attackCount;
        bool slam;
        Vector3 bodyScale;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            Hp = maxHp; Home = transform.position;
            if (body != null) bodyScale = body.localScale;
        }

        public static Enemy Nearest(Vector3 p, float range)
        {
            Enemy best = null; float bd = range * range;
            foreach (var e in All)
            {
                if (e.Dead) continue;
                var d = e.transform.position - p; d.y = 0;
                if (d.sqrMagnitude < bd) { bd = d.sqrMagnitude; best = e; }
            }
            return best;
        }

        public static void ResetAll()
        {
            foreach (var e in All) { e.Aggro = false; e.windupT = 0f; }
        }

        public void Freeze(float seconds) { freezeT = Mathf.Max(freezeT, seconds); }

        public void Damage(float d, Vector3 from, float knockback)
        {
            if (Dead) return;
            Hp -= d; Aggro = true; flashT = 0.15f;
            var dir = transform.position - from; dir.y = 0; dir.Normalize();
            knock = dir * (boss ? knockback * 0.35f : knockback);
            Fx.Burst(transform.position + Vector3.up * HeadHeight * 0.5f, Fx.SeasonColors[season], 8, 3f, 0.2f);
            if (Hp <= 0f) Die();
        }

        void Die()
        {
            Dead = true;
            All.Remove(this);
            Fx.Burst(transform.position + Vector3.up * HeadHeight * 0.5f, Fx.SeasonColors[season], boss ? 60 : 22, boss ? 7f : 4f, boss ? 0.45f : 0.3f, -0.05f);
            Fx.Ring(transform.position, boss ? 8f : 3f, Fx.SeasonColors[season], 0.7f);
            Fx.Flash(transform.position + Vector3.up, Fx.SeasonColors[season], 5f, 10f, 0.6f);
            var ps = PlayerStats.Instance;
            if (ps != null) ps.Heal(boss ? ps.maxHp * 0.25f : 3f);
            var pr = PlayerProgress.Instance;
            if (pr != null)
            {
                int c = PlayerProgress.CoinsFor(level, boss, season);
                pr.AddCoins(c);
                GameUI.CoinPopup(transform.position + Vector3.up * HeadHeight, c);
                Fx.Burst(transform.position + Vector3.up * 0.8f, new Color(1f, 0.85f, 0.25f), boss ? 40 : 10, 3.5f, 0.15f, 0.5f);
            }
            if (ZoneDirector.Instance != null)
            {
                if (boss) ZoneDirector.Instance.OnBossDefeated(season, transform.position);
                else ZoneDirector.Instance.OnMinionDefeated(season, tier, Home);
            }
            StartCoroutine(Vanish());
        }

        System.Collections.IEnumerator Vanish()
        {
            float t = 0f; Vector3 s0 = transform.localScale;
            while (t < 0.5f)
            {
                t += Time.deltaTime;
                transform.localScale = s0 * Mathf.Clamp01(1f - t / 0.5f);
                yield return null;
            }
            Destroy(gameObject);
        }

        void Update()
        {
            if (Dead) return;
            var gf = GameFlow.Instance;
            var player = ThirdPersonController.Instance;
            var stats = PlayerStats.Instance;
            if (gf == null || !gf.IsPlaying || player == null) return;

            float dt = Time.deltaTime;
            cd -= dt; freezeT -= dt; flashT -= dt;
            float slow = freezeT > 0f ? 0.25f : 1f;

            Vector3 pos = transform.position;
            Vector3 toP = player.transform.position - pos; toP.y = 0f;
            float dist = toP.magnitude;
            Vector3 toHome = Home - pos; toHome.y = 0f;
            bool playerDead = stats != null && stats.Dead;

            if (!Aggro && !playerDead && dist < aggroRange) Aggro = true;
            if (Aggro && (playerDead || toHome.magnitude > leash || dist > aggroRange * 2.8f)) Aggro = false;

            // 넉백
            if (knock.sqrMagnitude > 0.001f) { pos += knock * dt; knock = Vector3.Lerp(knock, Vector3.zero, dt * 9f); }

            bool moving = false;
            if (windupT > 0f)
            {
                windupT -= dt * slow;
                float k = 1f - Mathf.Clamp01(windupT / windup);
                if (body != null) body.localScale = bodyScale * (1f + 0.25f * Mathf.Sin(k * Mathf.PI));
                if (windupT <= 0f) DoAttack(player, stats, toP, dist);
            }
            else if (Aggro)
            {
                if (dist > attackRange)
                {
                    pos += toP.normalized * speed * slow * dt; moving = true;
                }
                else if (cd <= 0f) BeginAttack();
                if (toP.sqrMagnitude > 0.01f) Face(toP);
            }
            else if (toHome.magnitude > 0.6f)
            {
                pos += toHome.normalized * speed * 0.6f * dt; moving = true;
                Face(toHome);
                Hp = Mathf.Min(maxHp, Hp + maxHp * 0.1f * dt);
            }

            pos.y = Home.y;
            transform.position = pos;

            if (body != null)
            {
                if (windupT <= 0f) body.localScale = Vector3.Lerp(body.localScale, bodyScale, dt * 12f);
                float hop = moving ? Mathf.Abs(Mathf.Sin(Time.time * 7f + GetInstanceID())) * 0.18f * (boss ? 2f : 1f) : 0f;
                body.localPosition = new Vector3(0, hop, 0);
            }
        }

        void Face(Vector3 dir)
        {
            dir.y = 0;
            var want = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, 1f - Mathf.Exp(-10f * Time.deltaTime));
        }

        void BeginAttack()
        {
            attackCount++;
            slam = boss && attackCount % 3 == 0;
            windupT = slam ? windup * 1.6f : windup;
            if (slam) Fx.Ring(transform.position, 6f, new Color(1f, 0.25f, 0.2f), windupT, 0.3f, 1f);
        }

        void DoAttack(ThirdPersonController player, PlayerStats stats, Vector3 toP, float dist)
        {
            cd = attackCooldown;
            if (stats == null) return;
            if (slam)
            {
                Fx.Ring(transform.position, 6f, Fx.SeasonColors[season], 0.4f, 0.4f, 0.3f);
                Fx.Burst(transform.position + Vector3.up * 0.3f, Fx.SeasonColors[season], 30, 6f, 0.35f);
                if (dist < 6f) stats.Damage(damage * 1.5f);
            }
            else if (dist < attackRange + 0.8f)
            {
                stats.Damage(damage);
                Fx.Burst(player.transform.position + Vector3.up, new Color(1f, 0.4f, 0.35f), 8, 3f, 0.2f);
            }
        }

        // ---------- IMGUI: 체력바 ----------
        public static void DrawBars(Camera cam, Texture2D white, float scale, GUIStyle label)
        {
            foreach (var e in All)
            {
                if (e.Dead || e.boss || !e.Aggro && e.Hp >= e.maxHp) continue;
                Vector3 sp = cam.WorldToScreenPoint(e.transform.position + Vector3.up * (e.HeadHeight + 0.5f));
                if (sp.z < 0) continue;
                float w = (62f + e.tier * 14f) * scale, h = 8f * scale;
                Bar(new Rect(sp.x - w / 2, Screen.height - sp.y, w, h), e.Hp / e.maxHp, Fx.SeasonColors[e.season], white);
                if (label != null)
                {
                    var lr = new Rect(sp.x - 60f * scale, Screen.height - sp.y - 24f * scale, 120f * scale, 22f * scale);
                    var old = label.alignment; label.alignment = TextAnchor.MiddleCenter;
                    var oc = label.normal.textColor;
                    label.normal.textColor = new Color(0f, 0f, 0f, 0.7f); GUI.Label(new Rect(lr.x + 1, lr.y + 1, lr.width, lr.height), "Lv." + (e.level + 1), label);
                    label.normal.textColor = e.tier == 2 ? new Color(1f, 0.82f, 0.45f) : Color.white; GUI.Label(lr, "Lv." + (e.level + 1), label);
                    label.normal.textColor = oc; label.alignment = old;
                }
            }
        }

        public static Enemy ActiveBoss(Vector3 from)
        {
            foreach (var e in All) if (e.boss && !e.Dead && e.Aggro) return e;
            return null;
        }

        public static void Bar(Rect r, float frac, Color fill, Texture2D white)
        {
            GUI.color = new Color(0, 0, 0, 0.65f); GUI.DrawTexture(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), white);
            GUI.color = fill; GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(frac), r.height), white);
            GUI.color = Color.white;
        }
    }
}
