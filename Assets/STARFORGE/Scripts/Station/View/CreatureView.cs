using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Slimes (BM slimes.dmi: baby and adult jiggle, the feeding frames, dead) and monkeys (monkey.dmi by facing).</summary>
    public class CreatureView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> views = new List<SpriteRenderer>();

        public CreatureView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Creatures").transform;
            root.SetParent(parent, false);
        }

        public void Refresh()
        {
            int n = 0;
            float t = Time.time;
            foreach (Creature c in sim.Creatures)
            {
                if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                SpriteRenderer v = views[n++];
                v.enabled = true;
                v.transform.localScale = Vector3.one;
                if (c.Kind == "slime")
                {
                    string key = "slime_" + c.Colour.Replace(" ", "_");
                    bool eating = c.PreyAnimal != null || c.PreyCrew != null;
                    v.sprite = c.Dead ? SpriteLibrary.Get(key + "_dead") : SpriteLibrary.Frame(key + (eating ? "_eat" : c.Adult ? "_adult" : "_baby"), t + c.Id * 0.37f);
                    v.color = new Color(1f, 1f, 1f, c.Dead ? 0.8f : 0.92f);
                }
                else if (c.Kind == "fauna")
                {
                    // BM simple animals: the living picture by facing (S N E W), the dead one; a lunge when it strikes
                    FaunaDef d = StationSim.FaunaOf(c.Type);
                    if (d == null) { v.enabled = false; continue; }
                    if (c.Dead && !string.IsNullOrEmpty(d.deadSprite)) v.sprite = SpriteLibrary.Get(d.deadSprite);
                    else
                    {
                        Sprite[] f = SpriteLibrary.Frames(d.sprite);
                        v.sprite = f[Mathf.Clamp(c.Dead ? 0 : c.Facing, 0, f.Length - 1)];
                    }
                    bool hurt = c.Hurt > 5.6f;
                    v.color = c.Dead && string.IsNullOrEmpty(d.deadSprite) ? new Color(0.55f, 0.5f, 0.5f, 0.9f) : hurt ? new Color(1f, 0.55f, 0.55f) : Color.white;
                    Vector2 lunge = c.AttackAnim > 0f ? c.Velocity.normalized * 0f + FacingStep(c.Facing) * (c.AttackAnim * 0.6f) : Vector2.zero;
                    float bob = c.Dead ? 0f : Mathf.Abs(Mathf.Sin(t * 9f + c.Id)) * Mathf.Clamp01(c.Velocity.magnitude) * 0.05f;
                    v.transform.position = new Vector3(c.Position.x + lunge.x, c.Position.y - 0.2f + bob + lunge.y + (d.pixelH > 32 ? (d.pixelH - 32) / 64f : 0f), c.Position.y * 0.01f - 0.01f);
                    v.sortingOrder = StationRenderer.OrderPawns - (c.Dead ? 1 : 0);
                    // the goliath's tentacles about to burst from the ground
                    if (c.Telegraph > 0f)
                    {
                        if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                        SpriteRenderer tv = views[n++];
                        tv.enabled = true;
                        tv.sprite = SpriteLibrary.Get("glow");
                        tv.color = new Color(1f, 0.35f, 0.15f, 0.35f + 0.3f * Mathf.Sin(t * 30f));
                        tv.transform.position = new Vector3(c.TentacleAt.x, c.TentacleAt.y - 0.2f, 0f);
                        tv.transform.localScale = new Vector3(1.6f, 1.2f, 1f);
                        tv.sortingOrder = StationRenderer.OrderPawns - 2;
                    }
                    continue;
                }
                else
                {
                    Sprite[] f = SpriteLibrary.Frames(c.Dead ? "monkey_dead" : "monkey");
                    int dir = Mathf.Abs(c.Velocity.x) > Mathf.Abs(c.Velocity.y) ? (c.Velocity.x > 0f ? 2 : 3) : (c.Velocity.y > 0.05f ? 1 : 0);
                    v.sprite = f[Mathf.Clamp(c.Dead ? 0 : dir, 0, f.Length - 1)];
                    v.color = Color.white;
                }
                v.transform.position = new Vector3(c.Position.x, c.Position.y - 0.2f, c.Position.y * 0.01f - 0.01f);
                v.sortingOrder = StationRenderer.OrderPawns + (c.PreyCrew != null || c.PreyAnimal != null ? 1 : 0);
            }
            for (int i = n; i < views.Count; i++) views[i].enabled = false;
        }

        static Vector2 FacingStep(int f) { return f == 1 ? Vector2.up : f == 2 ? Vector2.right : f == 3 ? Vector2.left : Vector2.down; }
    }
}
