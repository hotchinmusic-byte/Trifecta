using UnityEngine;
using UnityEngine.InputSystem;

namespace Trifecta.Runtime.Water
{
    /// <summary>
    /// Smooth Boat Crew-style orbital follow camera for naval vessels.
    /// Hold Right Mouse Button to orbit; scroll wheel to zoom in/out.
    /// </summary>
    public class BoatCrewFollowCamera : MonoBehaviour
    {
        public Transform Target;
        public float Distance = 28f;
        public float MinDistance = 12f;
        public float MaxDistance = 75f;
        public float Pitch = 24f;
        public float YawOffset = 0f;
        public float FollowSmoothness = 6f;
        public float OrbitSensitivity = 0.25f;
        public float ZoomSensitivity = 2.5f;

        private float _smoothedYaw;

        private void Start()
        {
            if (Target != null)
            {
                _smoothedYaw = Target.eulerAngles.y;
            }
        }

        private void LateUpdate()
        {
            if (Target == null) return;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    YawOffset += delta.x * OrbitSensitivity;
                    Pitch = Mathf.Clamp(Pitch - delta.y * OrbitSensitivity, 8f, 68f);
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    Distance = Mathf.Clamp(Distance - Mathf.Sign(scroll) * ZoomSensitivity, MinDistance, MaxDistance);
                }
            }

            _smoothedYaw = Mathf.LerpAngle(_smoothedYaw, Target.eulerAngles.y, Time.deltaTime * 2.5f);
            Quaternion rot = Quaternion.Euler(Pitch, _smoothedYaw + YawOffset, 0f);
            Vector3 desiredPos = Target.position + Vector3.up * 2.2f - rot * Vector3.forward * Distance;

            transform.position = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-FollowSmoothness * Time.deltaTime));
            transform.LookAt(Target.position + Vector3.up * 1.6f);
        }
    }
}
