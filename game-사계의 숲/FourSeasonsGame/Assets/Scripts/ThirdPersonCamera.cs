using UnityEngine;
using UnityEngine.InputSystem;

namespace FourSeasons
{
    /// <summary>마우스/게임패드 오빗 3인칭 카메라. 벽에 가려지면 가까이 당겨진다.</summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public float distance = 7.5f;
        public float height = 1.7f;
        public float mouseSensitivity = 0.12f;
        public float stickSensitivity = 160f;
        public float minPitch = -8f;
        public float maxPitch = 65f;
        public bool controlEnabled = false;

        float yaw;
        float pitch = 18f;

        public float Yaw => yaw;

        public void SnapBehind(Transform t, float yawDeg)
        {
            yaw = yawDeg;
            pitch = 18f;
            target = t;
        }

        public void ComputePose(out Vector3 pos, out Quaternion rot)
        {
            Vector3 pivot = target.position + Vector3.up * height;
            rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 dir = rot * Vector3.back;
            float dist = distance;
            var hits = Physics.SphereCastAll(pivot, 0.25f, dir, distance, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(target)) continue;
                if (h.distance < dist) dist = Mathf.Max(1.2f, h.distance);
            }
            pos = pivot + dir * dist;
        }

        void Update()
        {
            if (!controlEnabled) return;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            Vector2 d = Vector2.zero;
            if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
                d += Mouse.current.delta.ReadValue() * mouseSensitivity;
            if (Gamepad.current != null)
                d += Gamepad.current.rightStick.ReadValue() * stickSensitivity * Time.deltaTime;
            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y, minPitch, maxPitch);
        }

        void LateUpdate()
        {
            if (!controlEnabled || target == null) return;
            ComputePose(out var p, out var r);
            transform.SetPositionAndRotation(p, r);
        }
    }
}
