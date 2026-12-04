using UnityEngine;
using UnityEngine.InputSystem;

namespace FourSeasons
{
    /// <summary>카메라 기준 이동, 달리기, 점프. 섬 가장자리(타원)를 넘지 않게 막는다.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class ThirdPersonController : MonoBehaviour
    {
        public static ThirdPersonController Instance { get; private set; }

        public Transform model;
        public ThirdPersonCamera cam;
        public float walkSpeed = 5.5f;
        public float runSpeed = 11f;
        public CharacterAnimator charAnim;          // 선택한 캐릭터의 애니메이터
        public float lockMoveUntil;                 // 공격·스킬 중 잠깐 멈춤
        public float CurrentSpeed { get; private set; }
        public bool IsGrounded => cc != null && cc.isGrounded;
        public float jumpSpeed = 7.5f;
        public float gravity = -22f;
        public float turnSpeed = 14f;
        public Vector2 islandRadius = new Vector2(36f, 20f);
        public bool controlEnabled = false;

        CharacterController cc;
        float vy;
        Vector3 startPos;
        float bobTime;
        Vector3 modelBase;
        Vector3 lastSafe;

        void Awake()
        {
            Instance = this;
            cc = GetComponent<CharacterController>();
            startPos = transform.position; lastSafe = startPos;
            if (model != null) modelBase = model.localPosition;
        }

        void Update()
        {
            Vector2 input = Vector2.zero;
            bool run = false, jump = false;
            if (controlEnabled)
            {
                var k = Keyboard.current;
                if (k != null)
                {
                    if (k.wKey.isPressed || k.upArrowKey.isPressed) input.y += 1;
                    if (k.sKey.isPressed || k.downArrowKey.isPressed) input.y -= 1;
                    if (k.dKey.isPressed || k.rightArrowKey.isPressed) input.x += 1;
                    if (k.aKey.isPressed || k.leftArrowKey.isPressed) input.x -= 1;
                    run |= k.leftShiftKey.isPressed;
                    jump |= k.spaceKey.wasPressedThisFrame;
                }
                var g = Gamepad.current;
                if (g != null)
                {
                    input += g.leftStick.ReadValue();
                    run |= g.leftStickButton.isPressed || g.rightTrigger.isPressed;
                    jump |= g.buttonSouth.wasPressedThisFrame;
                }
                input = Vector2.ClampMagnitude(input, 1f);
            }

            float yaw = cam != null ? cam.Yaw : 0f;
            Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            if (Time.time < lockMoveUntil) { input = Vector2.zero; jump = false; }
            Vector3 move = (fwd * input.y + right * input.x);
            float speed = run ? runSpeed : walkSpeed;
            CurrentSpeed = move.magnitude * speed;

            if (cc.isGrounded && vy < 0f) vy = -2f;
            if (jump && cc.isGrounded) vy = jumpSpeed;
            vy += gravity * Time.deltaTime;

            Vector3 vel = move * speed + Vector3.up * vy;
            if (impulseT > 0f) { impulseT -= Time.deltaTime; vel += impulse; }
            cc.Move(vel * Time.deltaTime);

            // 섬 가장자리 제한
            Vector3 p = transform.position;
            Vector3 cl = WorldMap.ClampInside(p, 1.2f);
            if ((cl - p).sqrMagnitude > 0.0001f)
            {
                cc.enabled = false;
                transform.position = cl;
                cc.enabled = true;
            }
            lastSafe = transform.position;
            if (transform.position.y < -20f)
            {
                cc.enabled = false;
                transform.position = WorldMap.RespawnPos(WorldMap.MapIndex(lastSafe));
                cc.enabled = true;
                vy = 0f;
            }

            if (move.sqrMagnitude > 0.01f && model != null)
            {
                Quaternion want = Quaternion.LookRotation(move, Vector3.up);
                model.rotation = Quaternion.Slerp(model.rotation, want, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
            }

            if (charAnim != null)
            {
                charAnim.Locomote(CurrentSpeed, cc.isGrounded || vy < 0f && vy > -3f, run);
            }
            // 애니메이션이 없는 모델일 때만 가벼운 상하 흔들림
            else if (model != null)
            {
                bool moving = move.sqrMagnitude > 0.01f && cc.isGrounded;
                bobTime += Time.deltaTime * (moving ? (run ? 14f : 10f) : 2f);
                float amp = moving ? 0.07f : 0.012f;
                model.localPosition = modelBase + Vector3.up * (Mathf.Abs(Mathf.Sin(bobTime)) * amp);
            }
        }

        Vector3 impulse; float impulseT;
        public void Impulse(Vector3 velocity, float duration) { impulse = velocity; impulseT = duration; }

        public void Teleport(Vector3 pos)
        {
            cc.enabled = false;
            transform.position = pos;
            cc.enabled = true;
            vy = 0f; lastSafe = pos;
        }
    }
}
