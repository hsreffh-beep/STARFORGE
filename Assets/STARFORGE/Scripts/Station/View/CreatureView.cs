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
        readonly Dictionary<int, float> deadAt = new Dictionary<int, float>();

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
                v.transform.localRotation = Quaternion.identity;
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
                    bool hasDead = !string.IsNullOrEmpty(d.deadSprite);
                    bool moving = !c.Dead && c.Velocity.sqrMagnitude > 0.02f;
                    float phase = t + c.Id * 0.37f;
                    if (c.Dead && hasDead) v.sprite = SpriteLibrary.Get(d.deadSprite);
                    else if (!c.Dead && d.frames > 1) v.sprite = SpriteLibrary.Frame(d.sprite + "_" + Mathf.Clamp(d.dirs >= 4 ? c.Facing : 0, 0, 3), phase);   // BM animation frames
                    else
                    {
                        Sprite[] f = SpriteLibrary.Frames(d.sprite);
                        v.sprite = f[Mathf.Clamp(c.Dead ? 0 : c.Facing, 0, f.Length - 1)];
                    }
                    // the moment it died: a dead sprite fades in, one without falls over (BM: icon_dead or the body tipped over)
                    float since;
                    if (!c.Dead) deadAt.Remove(c.Id);
                    else if (!deadAt.TryGetValue(c.Id, out since)) deadAt[c.Id] = since = t;
                    float fallK = c.Dead ? Mathf.Clamp01((t - (deadAt.ContainsKey(c.Id) ? deadAt[c.Id] : t)) / 0.35f) : 0f;
                    // hurt: a red flash and a shudder
                    float hurt = Mathf.Clamp01((c.Hurt - 5.4f) / 0.6f);
                    v.color = c.Dead && !hasDead ? new Color(0.6f, 0.55f, 0.55f, 0.95f) : Color.Lerp(Color.white, new Color(1f, 0.4f, 0.4f), hurt);
                    // a step: a hop and a waddle while it walks; at rest it breathes; a carp swims in the air
                    float spd = Mathf.Clamp01(c.Velocity.magnitude / Mathf.Max(0.3f, d.speed));
                    float step = phase * (6f + d.speed * 3f);
                    float hop = moving ? Mathf.Abs(Mathf.Sin(step)) * 0.06f * (0.4f + spd) : 0f;
                    float swim = d.space && !c.Dead ? Mathf.Sin(phase * 2.2f) * 0.06f : 0f;
                    float breathe = c.Dead ? 0f : Mathf.Sin(phase * 2.6f) * 0.025f;
                    float squash = moving ? Mathf.Sin(step * 2f) * 0.05f : breathe;
                    float tilt = moving ? Mathf.Sin(step) * 6f : 0f;
                    if (c.Dead && !hasDead) tilt = -90f * (1f - (1f - fallK) * (1f - fallK));
                    // the strike: a lunge at the target with a stretch
                    float atk = c.AttackAnim > 0f ? Mathf.Sin(Mathf.Clamp01(1f - c.AttackAnim / 0.25f) * Mathf.PI) : 0f;
                    Vector2 lunge = FacingStep(c.Facing) * (atk * 0.28f) + new Vector2(Mathf.Sin(t * 70f) * 0.03f * hurt, 0f);
                    float sx = 1f + atk * 0.1f - squash * 0.5f, sy = 1f + squash - atk * 0.05f;
                    v.transform.localScale = new Vector3(c.Facing == 3 ? sx : sx, sy, 1f);
                    v.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                    v.transform.position = new Vector3(c.Position.x + lunge.x, c.Position.y - 0.2f + hop + swim + lunge.y + (d.pixelH > 32 ? (d.pixelH - 32) / 64f : 0f), c.Position.y * 0.01f - 0.01f);
                    v.sortingOrder = StationRenderer.OrderPawns - (c.Dead ? 1 : 0);
                    // a soft shadow under it (lifted off the floor while it hops; a carp's hangs lower)
                    if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                    SpriteRenderer sh = views[n++];
                    sh.enabled = !c.Dead;
                    sh.sprite = SpriteLibrary.Get("disc");
                    sh.color = new Color(0f, 0f, 0f, 0.28f - hop * 1.5f);
                    float sw = d.pixelW / 32f * 0.55f * (1f - hop * 2f);
                    sh.transform.localScale = new Vector3(sw, sw * 0.32f, 1f);
                    sh.transform.localRotation = Quaternion.identity;
                    sh.transform.position = new Vector3(c.Position.x, c.Position.y - 0.42f - (d.space ? 0.15f : 0f), c.Position.y * 0.01f);
                    sh.sortingOrder = StationRenderer.OrderPawns - 2;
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
