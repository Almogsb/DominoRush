using DominoRush.Core.Accessibility;
using System.Collections.Generic;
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
        Strike,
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
                run = FirstPersonActive() ? 1f : 0f;
                Apply();
            }
        }

        // Dolly along the course behind the falling front. 0 returns to the shot's own framing.
        public void SetFollow(float distance)
        {
            if (distance <= 0f) stoneTarget = 0f;
            followTarget = AccessibilitySettings.ReducedMotion ? 0f : Mathf.Clamp(distance * 0.32f, 0f, 3.5f);
        }

        private float run; // 0 = looking over the kingdom, 1 = running beside the falling dominoes
        private float followTarget;
        private float follow;

        // First-person view: a push drops the player to eye height beside the line to run along with the falling front.
        // Between pushes the camera stands back, so the kingdom is what the player sees. Cinematic shots (raid, upgrade, world complete) keep their own framing.
        public static bool FirstPerson = true;
        private const float EyeHeight = 1.9f;
        private const float StonesBehind = 3.2f;
        private const float StonesAhead = 7f;
        private IReadOnlyList<DominoStone> course;
        private float stoneTarget;
        private float stoneNow;

        public void SetCourse(IReadOnlyList<DominoStone> stones)
        {
            course = stones;
            stoneTarget = 0f;
            stoneNow = 0f;
        }

        public void SetFollowStone(int index)
        {
            // Stop short of the finale so the last stones fall in front of the player, not through the lens.
            stoneTarget = AccessibilitySettings.ReducedMotion || course == null ? 0f : Mathf.Clamp(index, 0, course.Count - 12);
        }

        private bool FirstPersonActive()
        {
            if (!FirstPerson || course == null || course.Count < 2) return false;
            // Rise again before the last stones, so the finale plays in full view.
            return (shot == CameraShot.PushIn || shot == CameraShot.BigMoment) && stoneTarget < course.Count - 18;
        }

        // Point on the domino line at a fractional stone index; indices outside the line extrapolate its ends.
        private Vector3 CoursePoint(float index)
        {
            var last = course.Count - 1;
            var i = Mathf.Clamp(Mathf.FloorToInt(index), 0, last - 1);
            var a = course[i] != null && course[i].pivot != null ? course[i].pivot.position : Vector3.zero;
            var b = course[i + 1] != null && course[i + 1].pivot != null ? course[i + 1].pivot.position : a + Vector3.forward;
            return LerpUnclamped(a, b, index - i);
        }

        private static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t)
        {
            return a + ((b - a) * t);
        }

        public void Shake(float amount, float duration)
        {
            if (AccessibilitySettings.ReducedMotion) return;
            shakeAmount = amount;
            shakeDuration = duration;
            shakeTime = duration;
        }

        private Vector3 landmark;

        // The building the Upgrade shot shows.
        public void LookAtLandmark(Vector3 worldPosition)
        {
            landmark = worldPosition;
        }

        private Vector3 ShotPosition()
        {
            switch (shot)
            {
                case CameraShot.BigMoment: return focusPosition + new Vector3(0f, 1.0f, 1.3f);
                case CameraShot.Raid: return focusPosition + new Vector3(4.4f, 1.5f, 1.0f);
                case CameraShot.Upgrade: return landmark + new Vector3(-0.25f * landmark.x, 8.2f, -7.2f) + (landmark.z < 2f && landmark.x < 0f ? new Vector3(0.9f, 1.8f, 2.6f) : Vector3.zero); // Rocco stands in front of the near left plot: look over him
                case CameraShot.Strike: return landmark + new Vector3(-0.3f * landmark.x, 4.6f, -7.4f);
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
                case CameraShot.Upgrade: return Quaternion.LookRotation(landmark + new Vector3(0f, -0.6f, 0f) - positionNow); // a little low: the bottom panel covers the lower third
                case CameraShot.Strike: return Quaternion.LookRotation(landmark + new Vector3(0f, 0.2f, 0f) - positionNow);
                case CameraShot.WorldComplete: return Quaternion.LookRotation(homeLookPoint + new Vector3(0f, 0.5f, 0f) - positionNow);
                case CameraShot.BigMoment:
                case CameraShot.PushIn: return Quaternion.LookRotation(focusLookPoint - positionNow);
                default: return homeRotation;
            }
        }

        // Tall phones see less to the sides at the same angle: widen it so both rows of landmarks stay in view.
        private float HomeFov()
        {
            return cam == null ? homeFov : Mathf.Clamp(2f * Mathf.Atan(0.33f / cam.aspect) * Mathf.Rad2Deg, homeFov, 74f);
        }

        private float ShotFov()
        {
            var homeFov = HomeFov();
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
            run = Mathf.MoveTowards(run, FirstPersonActive() ? 1f : 0f, Time.deltaTime * (AccessibilitySettings.ReducedMotion ? 30f : 2.4f));
            follow = Mathf.Lerp(follow, followTarget, 1f - Mathf.Exp(-Time.deltaTime * 3.5f));
            stoneNow = Mathf.Lerp(stoneNow, stoneTarget, 1f - Mathf.Exp(-Time.deltaTime * 4.5f));
            if (shakeTime > 0f) shakeTime = Mathf.Max(0f, shakeTime - Time.unscaledDeltaTime);
            Apply();
        }

        private void Apply()
        {
            if (cam == null) return;
            var goalPosition = ShotPosition();
            var goalRotation = ShotRotation(goalPosition);
            position = Vector3.Lerp(homePosition, goalPosition, blend) + (Vector3.forward * (follow * blend));
            rotation = Quaternion.Slerp(homeRotation, goalRotation, blend);
            fov = Mathf.Lerp(HomeFov(), ShotFov(), blend);
            if (run > 0f && course != null && course.Count >= 2)
            {
                var k = Mathf.SmoothStep(0f, 1f, run);
                var eye = CoursePoint(stoneNow - StonesBehind);
                var ahead = CoursePoint(Mathf.Min(stoneNow + StonesAhead, course.Count - 1));
                // Step off the line a little so the nearest stones do not hide the ones behind them.
                var along = ahead - eye;
                along.y = 0f;
                var side = Vector3.Cross(Vector3.up, along.normalized);
                var standing = eye + (Vector3.up * EyeHeight) + (side * 0.9f);
                position = Vector3.Lerp(position, standing, k);
                rotation = Quaternion.Slerp(rotation, Quaternion.LookRotation(ahead + (Vector3.up * 0.5f) - standing), k);
                fov = Mathf.Lerp(fov, shot == CameraShot.BigMoment ? 74f : 66f, k);
            }

            cam.transform.position = position;
            cam.transform.rotation = rotation;
            cam.fieldOfView = fov;
            if (shakeTime > 0f && shakeDuration > 0f && !AccessibilitySettings.ReducedMotion)
            {
                var k = shakeTime / shakeDuration;
                // Perlin noise with a squared falloff and a little roll: reads as a hit, not a wobble.
                var n = Time.unscaledTime * 38f;
                var amp = shakeAmount * k * k;
                var offset = new Vector3(Mathf.PerlinNoise(n, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, n) - 0.5f, 0f) * (amp * 2.4f);
                cam.transform.position = position + (rotation * offset);
                cam.transform.rotation = rotation * Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(n, n) - 0.5f) * amp * 14f);
            }
        }
    }
}
