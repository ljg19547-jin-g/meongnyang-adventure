using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FourSeasons
{
    /// <summary>기본 공격 + 계절 스킬 4종. 스킬은 계절 수호자를 쓰러뜨려 조각을 얻으면 열린다(봄은 처음부터).</summary>
    public class PlayerCombat : MonoBehaviour
    {
        public static PlayerCombat Instance { get; private set; }

        public Transform model;
        public bool[] unlocked = { true, false, false, false };
        public float[] cooldown = { 12f, 8f, 6f, 10f };
        public static readonly string[] SkillNames = { "꽃비", "소나기", "낙엽 바람", "서리" };

        public float[] CdLeft { get; } = new float[4];
        float atkCd, lastAtk; int combo;

        void Awake() { Instance = this; }

        public void Unlock(int i) { if (i >= 0 && i < 4) unlocked[i] = true; }

        void Update()
        {
            var gf = GameFlow.Instance; var tpc = ThirdPersonController.Instance; var st = PlayerStats.Instance;
            for (int i = 0; i < 4; i++) CdLeft[i] = Mathf.Max(0f, CdLeft[i] - Time.deltaTime);
            atkCd -= Time.deltaTime;
            if (gf == null || !gf.IsPlaying || tpc == null || !tpc.controlEnabled || (st != null && st.Dead)) return;

            var k = Keyboard.current; var m = Mouse.current; var g = Gamepad.current;
            if (GameUI.Instance != null && GameUI.Instance.Busy) return;
            bool atk = (k != null && k.jKey.wasPressedThisFrame)
                    || (m != null && m.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked)
                    || (g != null && g.buttonWest.wasPressedThisFrame);
            if (atk) Attack();

            for (int i = 0; i < 4; i++)
            {
                bool press = false;
                if (k != null)
                {
                    var key = i == 0 ? k.digit1Key : i == 1 ? k.digit2Key : i == 2 ? k.digit3Key : k.digit4Key;
                    press |= key.wasPressedThisFrame;
                }
                if (g != null)
                {
                    var b = i == 0 ? g.dpad.up : i == 1 ? g.dpad.right : i == 2 ? g.dpad.down : g.dpad.left;
                    press |= b.wasPressedThisFrame;
                }
                if (press) UseSkill(i);
            }
        }

        Vector3 Pos => transform.position;

        void Face(Vector3 dir)
        {
            dir.y = 0;
            if (model != null && dir.sqrMagnitude > 0.001f) model.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        int CurSeason() { var s = GameFlow.Instance != null ? GameFlow.Instance.seasons : null; return s != null ? s.CurrentIndex : 0; }

        public void Attack()
        {
            if (atkCd > 0f) return;
            if (Time.time - lastAtk > 1.1f) combo = 0;
            lastAtk = Time.time;
            atkCd = 0.42f; combo = (combo + 1) % 3;
            var tpcA = ThirdPersonController.Instance;
            if (tpcA != null)
            {
                tpcA.lockMoveUntil = Time.time + 0.3f;
                if (tpcA.charAnim != null) tpcA.charAnim.PlayOnce(combo == 1 ? "slash1" : combo == 2 ? "slash2" : "slash3", 1.4f, 0.05f, 0.75f);
            }
            var t = Enemy.Nearest(Pos, 4.5f);
            if (t != null) Face(t.transform.position - Pos);
            Vector3 fwd = model != null ? model.forward : transform.forward;
            var prg = PlayerProgress.Instance;
            float am = prg != null ? prg.AtkMul : 1f;
            float dmg = (combo == 2 ? 20f : 12f) * am;
            float range = combo == 2 ? 3.4f : 2.7f;
            foreach (var e in new List<Enemy>(Enemy.All))
            {
                if (e == null || e.Dead) continue;
                Vector3 d = e.transform.position - Pos; d.y = 0;
                if (d.magnitude < range + e.radius && Vector3.Angle(fwd, d) < 75f) e.Damage(dmg, Pos, combo == 2 ? 6f : 3.5f);
            }
            var c = Fx.SeasonColors[CurSeason()];
            Fx.Ring(Pos + fwd * 1.1f, combo == 2 ? 2.2f : 1.5f, c, 0.25f, 0.16f, 0.4f);
            Fx.Burst(Pos + fwd * 1.5f + Vector3.up, c, combo == 2 ? 14 : 7, 3f, 0.18f, 0f);
        }

        public void UseSkill(int i)
        {
            if (!unlocked[i])
            {
                GameFlow.Instance.Toast("아직 잠겨 있어요. 해당 계절의 수호자를 쓰러뜨리면 열립니다", 2.5f);
                return;
            }
            if (CdLeft[i] > 0f) return;
            var prg = PlayerProgress.Instance;
            float pw = prg != null ? prg.SkillPower(i) : 1f;
            float am = prg != null ? prg.AtkMul : 1f;
            CdLeft[i] = cooldown[i] * (prg != null ? prg.SkillCdMul(i) : 1f);
            Color c = Fx.SeasonColors[i];
            var tpc = ThirdPersonController.Instance;
            Vector3 center = Pos;
            if (tpc != null && tpc.charAnim != null)
            {
                if (i == 2) tpc.charAnim.PlayOnce("slash3", 1.6f, 0.05f, 0.6f);
                else { tpc.charAnim.PlayOnce("cast", 1.3f, 0.06f, 0.9f); tpc.lockMoveUntil = Time.time + 0.45f; }
            }

            switch (i)
            {
                case 0: // 봄 꽃비: 회복
                    PlayerStats.Instance.Heal(40f * pw);
                    Fx.Ring(center, 4f, c, 0.8f, 0.25f, 0.2f);
                    Fx.Burst(center + Vector3.up * 3f, c, 50, 2.5f, 0.3f, 0.35f);
                    Fx.Flash(center + Vector3.up, c, 3f, 8f, 0.6f);
                    break;
                case 1: // 여름 소나기: 주변 광역
                    Fx.Ring(center, 7.5f, c, 0.55f, 0.35f, 0.1f);
                    Fx.Burst(center + Vector3.up * 5f, c, 70, 1.5f, 0.22f, 2.5f);
                    Fx.Flash(center + Vector3.up, c, 4f, 12f, 0.5f);
                    foreach (var e in new List<Enemy>(Enemy.All))
                        if (e != null && !e.Dead && Flat(e.transform.position - center) < 7.5f + e.radius) e.Damage(30f * pw * am, center, 7f);
                    break;
                case 2: // 가을 낙엽 바람: 돌진 + 경로 타격
                    {
                        Vector3 fwd = model != null ? model.forward : transform.forward;
                        if (tpc != null) tpc.Impulse(fwd * 24f, 0.28f);
                        Fx.Burst(center + Vector3.up, c, 40, 5f, 0.3f, 0f);
                        Fx.Flash(center + Vector3.up, c, 3f, 8f, 0.4f);
                        foreach (var e in new List<Enemy>(Enemy.All))
                        {
                            if (e == null || e.Dead) continue;
                            Vector3 d = e.transform.position - center; d.y = 0;
                            float along = Vector3.Dot(d, fwd), side = Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, fwd)));
                            if (along > -0.5f && along < 8f && side < 2f + e.radius) e.Damage(24f * pw * am, center, 10f);
                        }
                        break;
                    }
                case 3: // 겨울 서리: 광역 + 둔화
                    Fx.Ring(center, 8.5f, c, 0.7f, 0.3f, 0.1f);
                    Fx.Burst(center + Vector3.up * 1.5f, c, 60, 6f, 0.28f, -0.1f);
                    Fx.Flash(center + Vector3.up, c, 4f, 12f, 0.6f);
                    foreach (var e in new List<Enemy>(Enemy.All))
                        if (e != null && !e.Dead && Flat(e.transform.position - center) < 8.5f + e.radius) { e.Damage(14f * pw * am, center, 2f); e.Freeze(4f); }
                    break;
            }
        }

        static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
    }
}
