using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Camera that follows a target with inertia and leans into the direction of travel.
    /// Zoom uses whole pixel multiples and the position snaps to the pixel grid, so the pixel art stays crisp.
    /// A plain class driven by StationGame.LateUpdate: nothing is saved into the scene, so old scene data cannot freeze it.
    /// </summary>
    public class FollowCamera
    {
        const float Lead = 0.6f;
        const float FollowSmooth = 5f;
        const float LeadSmooth = 3f;

        public readonly Camera Cam;
        public float PixelScale = 2f;   // screen pixels per art pixel (2.5: between the old view and the close one)
        public CrewMember Target;
        public Vector2 FreeFocus;
        /// <summary>Locked onto the focus, no easing: aboard a flying shuttle the view rides with it instead of trailing.</summary>
        public bool Snap;
        Vector2 lead;
        Vector2 smooth;

        public FollowCamera(Camera cam) { Cam = cam; }

        public Vector3 Position { get { return Cam.transform.position; } }

        public void SnapTo(Vector2 p)
        {
            lead = Vector2.zero;
            smooth = p;
            Cam.transform.position = new Vector3(p.x, p.y, -10f);
        }

        float shake;
        public void AddShake(float amount) { shake = Mathf.Min(1f, Mathf.Max(shake, amount)); }

        public void Zoom(int delta) { PixelScale = Mathf.Clamp(PixelScale + delta * 0.25f, 1f, 5f); }

        /// <summary>Moves the camera one frame towards the target (or the free focus point when there is none).</summary>
        public void Step(float dt)
        {
            if (Cam == null) return;
            dt = Mathf.Clamp(dt, 0.001f, 0.1f);
            Cam.orthographic = true;
            Cam.orthographicSize = Screen.height / (2f * 32f * PixelScale);
            Vector2 goal;
            if (Target != null)
            {
                Vector2 v = Target.Velocity;
                Vector2 wantLead = v.sqrMagnitude > 0.01f ? v.normalized * Lead : Vector2.zero;
                lead = Vector2.Lerp(lead, wantLead, 1f - Mathf.Exp(-LeadSmooth * dt));
                goal = Target.Position + lead;
                if ((goal - smooth).sqrMagnitude > 400f) smooth = goal;
            }
            else goal = FreeFocus;
            smooth = Snap ? goal : Vector2.Lerp(smooth, goal, 1f - Mathf.Exp(-FollowSmooth * dt));
            float unit = 1f / (32f * PixelScale);
            Vector2 jolt = Vector2.zero;
            if (shake > 0.001f)
            {
                // Trauma-style shake: strength squared, decaying; whole pixels so the art stays crisp.
                float s = shake * shake * 0.35f;
                jolt = new Vector2(Mathf.PerlinNoise(Time.time * 30f, 1.7f) - 0.5f, Mathf.PerlinNoise(4.1f, Time.time * 30f) - 0.5f) * 2f * s;
                shake = Mathf.Max(0f, shake - dt * 1.6f);
            }
            Cam.transform.position = new Vector3(Mathf.Round((smooth.x + jolt.x) / unit) * unit, Mathf.Round((smooth.y + jolt.y) / unit) * unit, -10f);
        }
    }
}
