using DominoRush.Core.Accessibility;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    public enum CameraShot
    {
        Home,
        PushIn,
        BigMoment,
        Raid,
        Upgrade,
        WorldComplete,
    }

    public sealed class CameraRig : MonoBehaviour
    {
        private Camera cam;
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private Vector3 focusPosition;
        private Quaternion focusRotation;
        private Vector3 homeLookPoint;
        private Vector3 focusLookPoint;
        private float homeFov = 50f;
        private Vector3 position;
        private Quaternion rotation;
        private float fov;
        private float blend;
        private float targetBlend;
        private float shakeTime;
        private float shakeDuration;
        private float shakeAmount;
        private CameraShot shot = CameraShot.Home;

        public CameraShot CurrentShot => shot;

        public void Configure(Camera targetCamera, Vector3 home, Quaternion homeRot, Vector3 focus, Quaternion focusRot)
        {
            cam = targetCamera;
            homePosition = home;
            homeRotation = homeRot;
            focusPosition = focus;
            focusRotation = focusRot;
            homeLookPoint = home + homeRot * Vector3.forward * 10f;
            focusLookPoint = focus + focusRot * Vector3.forward * 10f;
            homeFov = targetCamera != null ? targetCamera.fieldOfView : 50f;
            blend = 0f;
            targetBlend = 0f;
            shot = CameraShot.Home;
            position = homePosition;
            rotation = homeRotation;
            fov = homeFov;
            Apply();
        }

        public void FocusCourse(bool focused)
        {
            SetShot(focused ? CameraShot.PushIn : CameraShot.Home);
        }

        public void SetShot(CameraShot next)
        {
            shot = next;
            // Blend is the push-in weight: Home = 0, push-in family = 1.
            targetBlend = next == CameraShot.Home ? 0f : 1f;
            if (AccessibilitySettings.ReducedMotion)
            {
                blend = targetBlend;
                Apply();
            }
        }

        public void Shake(float amount, float duration)
        {
            if (AccessibilitySettings.ReducedMotion) return;
            shakeAmount = amount;
            shakeDuration = duration;
            shakeTime = duration;
        }

        private Vector3 ShotPosition()
        {
            switch (shot)
            {
                case CameraShot.BigMoment: return focusPosition + new Vector3(0f, 1.0f, 1.3f);
                case CameraShot.Raid: return focusPosition + new Vector3(4.4f, 1.5f, 1.0f);
                case CameraShot.Upgrade: return focusPosition + new Vector3(-3.6f, 2.0f, -0.8f);
                case CameraShot.WorldComplete: return homePosition + new Vector3(0f, 2.4f, -2.0f);
                case CameraShot.PushIn: return focusPosition;
                default: return homePosition;
            }
        }

        private Quaternion ShotRotation(Vector3 positionNow)
        {
            switch (shot)
            {
                case CameraShot.Raid: return Quaternion.LookRotation(focusLookPoint + new Vector3(2.4f, 0.2f, 0f) - positionNow);
                case CameraShot.Upgrade: return Quaternion.LookRotation(focusLookPoint + new Vector3(-1.4f, 0.2f, 0f) - positionNow);
                case CameraShot.WorldComplete: return Quaternion.LookRotation(homeLookPoint + new Vector3(0f, 0.5f, 0f) - positionNow);
                case CameraShot.BigMoment:
                case CameraShot.PushIn: return Quaternion.LookRotation(focusLookPoint - positionNow);
                default: return homeRotation;
            }
        }

        private float ShotFov()
        {
            switch (shot)
            {
                case CameraShot.BigMoment: return homeFov * 1.15f;
                case CameraShot.WorldComplete: return homeFov * 1.08f;
                case CameraShot.Raid:
                case CameraShot.Upgrade: return homeFov * 0.96f;
                case CameraShot.PushIn: return homeFov * 0.92f;
                default: return homeFov;
            }
        }

        private void Update()
        {
            var speed = AccessibilitySettings.ReducedMotion ? 30f : 5.5f;
            blend = Mathf.MoveTowards(blend, targetBlend, Time.deltaTime * speed);
            if (shakeTime > 0f) shakeTime = Mathf.Max(0f, shakeTime - Time.deltaTime);
            Apply();
        }

        private void Apply()
        {
            if (cam == null) return;
            var goalPosition = ShotPosition();
            var goalRotation = ShotRotation(goalPosition);
            position = Vector3.Lerp(homePosition, goalPosition, blend);
            rotation = Quaternion.Slerp(homeRotation, goalRotation, blend);
            fov = Mathf.Lerp(homeFov, ShotFov(), blend);
            cam.transform.position = position;
            cam.transform.rotation = rotation;
            cam.fieldOfView = fov;
            if (shakeTime > 0f && shakeDuration > 0f && !AccessibilitySettings.ReducedMotion)
            {
                var k = shakeTime / shakeDuration;
                cam.transform.position = position + new Vector3(Mathf.Sin(Time.time * 43f), Mathf.Sin(Time.time * 31f), 0f) * (shakeAmount * k);
            }
        }
    }
}
