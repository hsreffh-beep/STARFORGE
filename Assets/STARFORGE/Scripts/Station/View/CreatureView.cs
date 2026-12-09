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
        readonly Dictionary<int, Vector2> shown = new Dictionary<int, Vector2>();
        readonly Dictionary<int, float> moveAmt = new Dictionary<int, float>();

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
                    // out of the player's sight (behind walls and shut doors): not drawn, like people
                    if (!FogOfWar.Visible(c.Position)) { v.enabled = false; continue; }
                    // drawn a little behind the simulation, eased: no stutter when it slides along a wall or turns
                    Vector2 disp;
                    if (!shown.TryGetValue(c.Id, out disp) || (disp - c.Position).sqrMagnitude > 4f) disp = c.Position;
                    disp = Vector2.Lerp(disp, c.Position, 1f - Mathf.Exp(-Time.deltaTime * 16f));
                    shown[c.Id] = disp;
                    float mv;
                    moveAmt.TryGetValue(c.Id, out mv);
                    mv = Mathf.MoveTowards(mv, !c.Dead && c.Velocity.sqrMagnitude > 0.02f ? 1f : 0f, Time.deltaTime * 5f);
                    moveAmt[c.Id] = mv;
                    bool hasDead = !string.IsNullOrEmpty(d.deadSprite);
                    bool moving = mv > 0.05f;
                    float phase = t + c.Id * 0.37f;
                    if (c.Dead && hasDead) v.sprite = SpriteLibrary.Get(d.deadSprite);
                    else if (!c.Dead && d.frames > 1) v.sprite = SpriteLibrary.Frame(d.sprite + "_" + Mathf.Clamp(d.dirs >= 4 ? c.Facing : 0, 0, 3), phase);   // BM animation frames
                    else
                    {
                        // "char:" fauna are people drawn from body parts and worn items (ash walkers)
                        Sprite[] f = d.sprite == "char:ashwalker" ? CharacterSprites.AshWalker : SpriteLibrary.Frames(d.sprite);
                        v.sprite = f[Mathf.Clamp(c.Dead ? 0 : c.Facing, 0, f.Length - 1)];
                    }
                    // the moment it died: a dead sprite fades in, one without falls over (BM: icon_dead or the body tipped over)
                    float since;
                    if (!c.Dead) deadAt.Remove(c.Id);
                    else if (!deadAt.TryGetValue(c.Id, out since)) deadAt[c.Id] = since = t;
                    float fallK = c.Dead ? Mathf.Clamp01((t - (deadAt.ContainsKey(c.Id) ? deadAt[c.Id] : t)) / 0.35f) : 0f;
                    // hurt: a red flash and a shudder
                    float hurt = c.Dead ? 0f : Mathf.Clamp01((c.Hurt - 5.4f) / 0.6f);   // the dead do not flinch (Hurt stops counting down)
                    v.color = c.Dead && !hasDead ? new Color(0.6f, 0.55f, 0.55f, 0.95f) : Color.Lerp(Color.white, new Color(1f, 0.4f, 0.4f), hurt);
                    // a step: a hop and a waddle while it walks; at rest it breathes; a carp swims in the air
                    float spd = Mathf.Clamp01(c.Velocity.magnitude / Mathf.Max(0.3f, d.speed));
                    float step = phase * (6f + d.speed * 3f);
                    float hop = moving ? Mathf.Abs(Mathf.Sin(step)) * 0.06f * (0.4f + spd) * mv : 0f;
                    float swim = d.space && !c.Dead ? Mathf.Sin(phase * 2.2f) * 0.06f : 0f;
                    float breathe = c.Dead ? 0f : Mathf.Sin(phase * 2.6f) * 0.025f;
                    float squash = Mathf.Lerp(breathe, Mathf.Sin(step * 2f) * 0.04f, mv);
                    float tilt = Mathf.Sin(step) * 4f * mv;
                    if (c.Dead && !hasDead) tilt = -90f * (1f - (1f - fallK) * (1f - fallK));
                    // the strike: a lunge at the target with a stretch
                    float atk = c.AttackAnim > 0f ? Mathf.Sin(Mathf.Clamp01(1f - c.AttackAnim / 0.25f) * Mathf.PI) : 0f;
                    // hit: one short knock away from the blow that settles, not a buzz
                    Vector2 lunge = FacingStep(c.Facing) * (atk * 0.28f) - FacingStep(c.Facing) * (hurt * hurt * 0.08f);
                    float sx = 1f + atk * 0.1f - squash * 0.5f, sy = 1f + squash - atk * 0.05f;
                    v.transform.localScale = new Vector3(c.Facing == 3 ? sx : sx, sy, 1f);
                    v.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                    // up in the sky (the drake's swoop): it rises off the screen's floor, shrinks into the distance and fades
                    float lift = c.Lift * c.Lift;
                    float rise = lift * 7f;
                    if (lift > 0f) { v.transform.localScale *= 1f - lift * 0.35f; Color lc = v.color; lc.a *= 1f - lift * 0.85f; v.color = lc; }
                    // a boss gathering itself for a big attack glows
                    if (c.Telegraph > 0f && !c.Dead) v.color = Color.Lerp(v.color, new Color(1f, 1f, 1f, v.color.a), 0.5f + 0.5f * Mathf.Sin(t * 30f));
                    v.transform.position = new Vector3(disp.x + lunge.x, disp.y - 0.2f + hop + swim + rise + lunge.y + (d.pixelH > 32 ? (d.pixelH - 32) / 64f : 0f), disp.y * 0.01f - 0.01f);
                    v.sortingOrder = lift > 0.05f ? StationRenderer.OrderHigh : StationRenderer.OrderPawns - (c.Dead ? 1 : 0);
                    // a soft shadow under it (lifted off the floor while it hops; a carp's hangs lower)
                    if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                    SpriteRenderer sh = views[n++];
                    sh.enabled = !c.Dead;
                    sh.sprite = SpriteLibrary.Get("disc");
                    sh.color = new Color(0f, 0f, 0f, (0.28f - hop * 1.5f) * (1f + lift * 0.6f));
                    float sw = d.pixelW / 32f * 0.55f * (1f - hop * 2f) * (1f + lift * 0.8f);   // a flyer's shadow spreads below it
                    sh.transform.localScale = new Vector3(sw, sw * 0.32f, 1f);
                    sh.transform.localRotation = Quaternion.identity;
                    sh.transform.position = new Vector3(disp.x, disp.y - 0.42f - (d.space ? 0.15f : 0f), disp.y * 0.01f);
                    sh.sortingOrder = StationRenderer.OrderPawns - 2;
                    continue;
                }
                else if (StationSim.IsBotKind(c.Kind))
                {
                    // BM bots from aibots.dmi: four facings (the cleanbot only has one), an off/working state;
                    // a broken bot lies on its side
                    if (!FogOfWar.Visible(c.Position)) { v.enabled = false; continue; }
                    string strip = "medibot";
                    int dirs = 4;
                    if (c.Kind == "secbot") strip = c.BotTargetCrew != null ? "secbot_hunt" : "secbot";
                    else if (c.Kind == "firebot") strip = !c.BotOn ? "firebot_off" : c.BotStationary ? "firebot_stationary" : "firebot_on";
                    else if (c.Kind == "cleanbot")
                    {
                        strip = !c.BotOn ? "cleanbot_off" : c.BotWorking ? "cleanbot_clean" : "cleanbot_on";
                        dirs = 1;
                    }
                    else if (c.Kind == "honkbot")
                    {
                        strip = !c.BotOn ? "honkbot_off" : c.BotHonk > 0f ? "honkbot_honk" : "honkbot";
                        dirs = 4;
                    }
                    else if (c.Kind == "floorbot")
                    {
                        strip = !c.BotOn ? "floorbot_off" : c.BotWorking ? "floorbot_work" : "floorbot_on";
                        dirs = 4;
                    }
                    Sprite[] f = SpriteLibrary.Frames(strip);
                    if (dirs >= 4 && f.Length >= 4)
                    {
                        int per = Mathf.Max(1, f.Length / dirs);
                        int idx = Mathf.Clamp(c.Facing, 0, dirs - 1) * per + (per > 1 ? Mathf.FloorToInt(t * 8f) % per : 0);
                        v.sprite = f[Mathf.Clamp(idx, 0, f.Length - 1)];
                    }
                    else v.sprite = f.Length > 1 ? f[Mathf.FloorToInt(t * 10f) % f.Length] : f[0];
                    v.transform.localRotation = c.Dead ? Quaternion.Euler(0f, 0f, -90f) : Quaternion.identity;
                    v.color = c.Dead ? new Color(0.6f, 0.55f, 0.55f, 0.95f) : Color.white;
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
            // goliath tentacles: BM Goliath_tentacle_spawn / wiggle / retract, rising out of the ground (BELOW_MOB_LAYER)
            foreach (Tentacle tn in sim.Tentacles)
            {
                if (!FogOfWar.Visible(tn.Pos)) continue;
                if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                SpriteRenderer tv = views[n++];
                tv.enabled = true;
                string strip = tn.Stage == 0 ? "fauna_tentacle_spawn_0" : tn.Stage == 3 ? "fauna_tentacle_retract_0" : "fauna_tentacle_wiggle_0";
                Sprite[] fr = SpriteLibrary.Frames(strip);
                float stageLen = tn.Stage == 0 ? 0.7f : tn.Stage == 1 ? 0.3f : tn.Stage == 2 ? 1f : 0.7f;
                int fi = tn.Stage == 2 ? Mathf.FloorToInt(t * 10f) % fr.Length : Mathf.Clamp(Mathf.FloorToInt((1f - tn.Timer / stageLen) * fr.Length), 0, fr.Length - 1);
                tv.sprite = fr[fi];
                tv.color = Color.white;
                tv.transform.localScale = Vector3.one;
                tv.transform.localRotation = Quaternion.identity;
                tv.transform.position = new Vector3(tn.Pos.x, tn.Pos.y - 0.1f, tn.Pos.y * 0.01f + 0.005f);
                tv.sortingOrder = StationRenderer.OrderPawns - 1;
                // the ground cracks where it is about to come up (the warning, BM: the spawn animation itself)
                if (tn.Stage == 0)
                {
                    if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                    SpriteRenderer wv = views[n++];
                    wv.enabled = true;
                    wv.sprite = SpriteLibrary.Get("disc");
                    wv.color = new Color(0.25f, 0.08f, 0.05f, 0.55f * (1f - tn.Timer / 0.7f) + 0.15f);
                    wv.transform.localScale = new Vector3(0.9f, 0.45f, 1f);
                    wv.transform.localRotation = Quaternion.identity;
                    wv.transform.position = new Vector3(tn.Pos.x, tn.Pos.y - 0.35f, tn.Pos.y * 0.01f + 0.01f);
                    wv.sortingOrder = StationRenderer.OrderPawns - 2;
                }
            }
            // necropolis tendrils (BM nest.dmi "tendril", 32x64): writhing; hit, they flash; dying, they shake and sink
            foreach (Tendril td in sim.Tendrils)
            {
                if (!FogOfWar.Visible(td.Pos)) continue;
                if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                SpriteRenderer dv = views[n++];
                dv.enabled = true;
                dv.sprite = SpriteLibrary.Frame("fx_tendril", t + td.Id * 0.7f);
                float shake = td.Dead ? Mathf.Sin(t * 60f) * 0.06f : 0f;
                float sink = td.Dead && td.CollapseTimer >= 0f ? Mathf.Clamp01(1f - td.CollapseTimer / 5f) * 0.5f : 0f;
                dv.color = td.Hurt > 0f ? new Color(1f, 0.5f, 0.45f) : td.Dead ? new Color(1f, 0.75f, 0.6f) : Color.white;
                dv.transform.localScale = Vector3.one;
                dv.transform.localRotation = Quaternion.identity;
                dv.transform.position = new Vector3(td.Pos.x + shake, td.Pos.y + 0.3f - sink, td.Pos.y * 0.01f - 0.01f);
                dv.sortingOrder = StationRenderer.OrderPawns;
                // its lava glow on the ground (BM light_emitter/tendril, LIGHT_COLOR_LAVA)
                if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                SpriteRenderer gv = views[n++];
                gv.enabled = true;
                gv.sprite = SpriteLibrary.Get("disc");
                gv.color = new Color(1f, 0.35f, 0.1f, 0.22f + 0.06f * Mathf.Sin(t * 2.3f + td.Id));
                gv.transform.localScale = new Vector3(2.6f, 1.6f, 1f);
                gv.transform.localRotation = Quaternion.identity;
                gv.transform.position = new Vector3(td.Pos.x, td.Pos.y - 0.35f, td.Pos.y * 0.01f + 0.02f);
                gv.sortingOrder = StationRenderer.OrderPawns - 3;
            }
            // blueprints (StationSim.Blueprints): a pale blue plan of the thing on its tile, breathing slowly; a red one to take down
            foreach (Blueprint bp in sim.Blueprints)
            {
                Vector2 bc = new Vector2(bp.Cell.x + 0.5f, bp.Cell.y + 0.5f);
                if (!FogOfWar.Visible(bc)) continue;
                if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                SpriteRenderer bv = views[n++];
                bv.enabled = true;
                bv.sprite = SpriteLibrary.Get("white");
                bool rm = bp.Kind == "remove";
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * 2.4f + bp.Cell.x * 0.7f + bp.Cell.y * 0.3f);
                Color bcol = rm ? new Color(1f, 0.35f, 0.3f) : bp.Kind == "window" ? new Color(0.55f, 0.9f, 1f) : bp.Kind == "floor" ? new Color(0.5f, 0.75f, 1f) : new Color(0.35f, 0.6f, 1f);
                bcol.a = (bp.Kind == "floor" ? 0.16f : 0.26f) + 0.08f * pulse;
                bv.color = bcol;
                float side = bp.Kind == "grille" ? 0.7f : 0.94f;
                float ppu = bv.sprite != null ? bv.sprite.pixelsPerUnit / Mathf.Max(1f, bv.sprite.rect.width) : 1f;
                bv.transform.localScale = new Vector3(side * ppu, (bp.Kind == "wall" ? 1.3f : side) * ppu, 1f);
                bv.transform.localRotation = Quaternion.identity;
                bv.transform.position = new Vector3(bc.x, bc.y + (bp.Kind == "wall" ? 0.15f : 0f), bc.y * 0.01f - 0.03f);
                bv.sortingOrder = bp.Kind == "floor" ? StationRenderer.OrderObjects : StationRenderer.OrderPawns - 1;
            }
            // fireplaces burning: BM fireplace_fire1 (little fuel) or fireplace_fire4 and the glow, by the hearth's facing
            foreach (Hearth h in sim.Hearths)
            {
                if (!h.Lit || !FogOfWar.Visible(h.Center)) continue;
                int hd = h.Dir == 1 ? 1 : h.Dir == 4 ? 2 : h.Dir == 8 ? 3 : 0;   // DM S N E W
                foreach (string strip in new[] { (h.BurnLeft < 150f ? "fx_hearth_low_" : "fx_hearth_fire_") + hd, "fx_hearth_glow_" + hd })
                {
                    if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                    SpriteRenderer fv = views[n++];
                    fv.enabled = true;
                    fv.sprite = SpriteLibrary.Frame(strip, t + h.X * 0.3f);
                    fv.color = Color.white;
                    fv.transform.localScale = Vector3.one;
                    fv.transform.localRotation = Quaternion.identity;
                    fv.transform.position = new Vector3(h.Center.x, h.Center.y, h.Y * 0.01f - 0.02f);
                    fv.sortingOrder = StationRenderer.OrderObjects + 1;
                }
            }
            // the bosses' marked tiles (BM temp_visual/target, hierophant blast, dragon_swoop "certain death"): a mark that
            // fills in as the strike comes; fire rain shows its fireball falling onto it
            foreach (BossHazard h in sim.BossHazards)
            {
                if (!FogOfWar.Visible(h.Pos)) continue;
                float k = h.Total > 0f ? Mathf.Clamp01(1f - h.Delay / h.Total) : 1f;
                Color hc = h.Kind == "blast" ? new Color(0.7f, 0.35f, 1f) : h.Kind == "firerain" ? new Color(1f, 0.45f, 0.1f) : new Color(1f, 0.1f, 0.08f);
                float size = Mathf.Max(0.9f, h.Radius * 2f);
                if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                SpriteRenderer ov = views[n++];
                ov.enabled = true;
                ov.sprite = SpriteLibrary.Get("disc");
                ov.color = new Color(hc.r, hc.g, hc.b, 0.18f + 0.12f * Mathf.Sin(t * 18f));
                ov.transform.localScale = new Vector3(size, size * 0.8f, 1f);
                ov.transform.localRotation = Quaternion.identity;
                ov.transform.position = new Vector3(h.Pos.x, h.Pos.y - 0.1f, h.Pos.y * 0.01f + 0.02f);
                ov.sortingOrder = StationRenderer.OrderPawns - 3;
                if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                SpriteRenderer iv = views[n++];
                iv.enabled = true;
                iv.sprite = SpriteLibrary.Get("disc");
                iv.color = new Color(hc.r, hc.g, hc.b, 0.25f + 0.45f * k);
                iv.transform.localScale = new Vector3(size * k, size * 0.8f * k, 1f);
                iv.transform.localRotation = Quaternion.identity;
                iv.transform.position = ov.transform.position;
                iv.sortingOrder = StationRenderer.OrderPawns - 2;
                if (h.Kind == "firerain")
                {
                    if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Creature", Vector3.zero, StationRenderer.OrderPawns));
                    SpriteRenderer fv = views[n++];
                    fv.enabled = true;
                    Sprite[] bf = SpriteLibrary.Frames("fx_boom");
                    fv.sprite = bf[Mathf.Min(1, bf.Length - 1)];
                    fv.color = new Color(1f, 0.8f, 0.5f, Mathf.Clamp01(k * 2f));
                    fv.transform.localScale = Vector3.one * 0.35f;
                    fv.transform.localRotation = Quaternion.Euler(0f, 0f, t * 200f);
                    fv.transform.position = new Vector3(h.Pos.x, h.Pos.y + (1f - k) * 6f, h.Pos.y * 0.01f - 0.05f);
                    fv.sortingOrder = StationRenderer.OrderHigh;
                }
            }
            for (int i = n; i < views.Count; i++) views[i].enabled = false;
        }

        static Vector2 FacingStep(int f) { return f == 1 ? Vector2.up : f == 2 ? Vector2.right : f == 3 ? Vector2.left : Vector2.down; }
    }
}
