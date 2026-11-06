using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Composes a character from BlueMoon body parts, accessories, hair and job clothing into one 4-direction
    /// texture (S, N, E, W). Matrixed accessories use the red/green/blue channels as masks for three colours.
    /// </summary>
    public static class CharacterSprites
    {
        static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();
        static readonly Dictionary<string, Color32[]> parts = new Dictionary<string, Color32[]>();
        const int W = 128, H = 32;

        static Color32[] Part(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Color32[] px;
            if (parts.TryGetValue(name, out px)) return px;
            Texture2D t = Resources.Load<Texture2D>("Characters/" + name);
            px = null;
            if (t != null && t.width == W && t.height == H)
            {
                try { px = t.GetPixels32(); }
                catch (UnityException) { Debug.LogWarning("STARFORGE: Characters/" + name + " is not readable"); }
            }
            parts[name] = px;
            return px;
        }

        static void Blend(Color32[] dst, Color32[] src, Color tint)
        {
            if (src == null) return;
            for (int i = 0; i < dst.Length; i++)
            {
                Color32 s = src[i];
                if (s.a == 0) continue;
                Over(dst, i, s.r * tint.r, s.g * tint.g, s.b * tint.b, s.a / 255f);
            }
        }

        /// <summary>Matrix colouring: pixel = r·c1 + g·c2 + b·c3.</summary>
        static void BlendMatrix(Color32[] dst, Color32[] src, Color c1, Color c2, Color c3)
        {
            if (src == null) return;
            for (int i = 0; i < dst.Length; i++)
            {
                Color32 s = src[i];
                if (s.a == 0) continue;
                float r = s.r / 255f, g = s.g / 255f, b = s.b / 255f;
                Over(dst, i, (c1.r * r + c2.r * g + c3.r * b) * 255f, (c1.g * r + c2.g * g + c3.g * b) * 255f, (c1.b * r + c2.b * g + c3.b * b) * 255f, s.a / 255f);
            }
        }

        static void Over(Color32[] dst, int i, float r, float g, float b, float a)
        {
            Color32 d = dst[i];
            float da = d.a / 255f;
            float oa = a + da * (1f - a);
            if (oa <= 0f) return;
            dst[i] = new Color32(
                (byte)Mathf.Clamp((r * a + d.r * da * (1f - a)) / oa, 0f, 255f),
                (byte)Mathf.Clamp((g * a + d.g * da * (1f - a)) / oa, 0f, 255f),
                (byte)Mathf.Clamp((b * a + d.b * da * (1f - a)) / oa, 0f, 255f),
                (byte)(oa * 255f));
        }

        static void Accessory(Color32[] px, CharacterProfile p, string id, bool front)
        {
            AccessoryDef a = ContentDB.Instance.Accessory(id);
            if (a == null) return;
            string part = front ? a.front : a.behind;
            if (string.IsNullOrEmpty(part)) return;
            if (a.matrixed) BlendMatrix(px, Part(part), p.mutant1, p.mutant2, p.mutant3);
            else Blend(px, Part(part), a.group == "horns" ? p.mutant3 : p.mutant1);
        }

        /// <summary>BM overlay order: under the hair, then mask and head above it.</summary>
        static readonly string[] UnderHair = { "uniform", "blood_uniform", "feet", "blood_feet", "gloves", "blood_hands", "ears", "suit", "blood_suit", "eyes", "belt", "back" };
        static readonly string[] OverHair = { "mask", "head", "blood_head" };

        /// <summary>Sprites facing S, N, E, W for the editor preview. <paramref name="uniform"/> false shows casual clothes instead of the job outfit.</summary>
        public static Sprite[] Get(CharacterProfile p, JobDef job, bool uniform = true)
        {
            JobDef outfit = uniform ? job : CrewCatalog.Instance.Job("assistant");
            Dictionary<string, string> worn = new Dictionary<string, string>();
            if (outfit != null)
                foreach (OutfitItem o in outfit.outfit)
                {
                    ItemDef d = ContentDB.Instance.Item(o.type);
                    if (d != null && !string.IsNullOrEmpty(d.worn)) worn[o.slot] = d.worn;
                }
            return Compose(p, worn);
        }

        /// <summary>A crew member as they are dressed right now: take the jumpsuit off and the body shows.</summary>
        public static Sprite[] ForCrew(CrewMember c)
        {
            Dictionary<string, string> worn = new Dictionary<string, string>();
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn)
            {
                ItemEntity e = kv.Value;
                if (e == null || string.IsNullOrEmpty(e.Def.worn)) continue;
                if (kv.Key == "mask" && e.On) continue;   // pushed down off the face
                worn[kv.Key] = e.Rolled && !string.IsNullOrEmpty(e.Def.wornAlt) ? e.Def.wornAlt : e.Def.worn;
                // Blood on clothes (BM blood overlays).
                if (e.Bloody)
                {
                    if (kv.Key == "uniform") worn["blood_uniform"] = "fx_uniformblood";
                    if (kv.Key == "suit") worn["blood_suit"] = "fx_suitblood";
                    if (kv.Key == "feet") worn["blood_feet"] = "fx_shoeblood";
                    if (kv.Key == "gloves") worn["blood_hands"] = "fx_bloodyhands";
                    if (kv.Key == "head") worn["blood_head"] = "fx_helmetblood";
                }
            }
            if (c.BloodyHands) worn["blood_hands"] = "fx_bloodyhands";
            int missing = 0, battered = 0;
            for (int z = 0; z < 6; z++)
            {
                if (c.LimbMissing[z]) missing |= 1 << z;
                else if (c.Limb[z] > 40f) battered |= 1 << z;
            }
            return Compose(c.Profile, worn, missing, battered, c.Disfigured);
        }

        /// <summary>Body part sprites of one zone (Zones order: head, chest, l_arm, r_arm, l_leg, r_leg).</summary>
        static string[] ZoneParts(string sp, string g, int z)
        {
            switch (z)
            {
                case 0: return new[] { "body_" + sp + "_" + g + "_head" };
                case 2: return new[] { "body_" + sp + "_l_arm", "body_" + sp + "_l_hand" };
                case 3: return new[] { "body_" + sp + "_r_arm", "body_" + sp + "_r_hand" };
                case 4: return new[] { "body_" + sp + "_l_leg_front" };
                case 5: return new[] { "body_" + sp + "_r_leg_front" };
            }
            return new string[0];
        }

        static int ZoneOf(string sp, string g, string part)
        {
            for (int z = 0; z < 6; z++) if (System.Array.IndexOf(ZoneParts(sp, g, z), part) >= 0) return z;
            return 1;
        }

        static Sprite[] Compose(CharacterProfile p, Dictionary<string, string> worn, int missing = 0, int battered = 0, bool disfigured = false)
        {
            System.Text.StringBuilder kb = new System.Text.StringBuilder(p.AppearanceKey);
            kb.Append("|m").Append(missing).Append("|b").Append(battered).Append(disfigured ? "|d" : "");
            foreach (string slot in UnderHair) { string w; if (worn.TryGetValue(slot, out w)) kb.Append('|').Append(w); }
            foreach (string slot in OverHair) { string w; if (worn.TryGetValue(slot, out w)) kb.Append('|').Append(w); }
            string key = kb.ToString();
            Sprite[] s;
            if (cache.TryGetValue(key, out s)) return s;

            Color32[] px = new Color32[W * H];
            string sp = CrewCatalog.BodyOf(p.species);
            string g = p.female ? "f" : "m";
            string[] accs = { p.wings, p.tail, p.ears, p.snout, p.horns, p.frills };
            foreach (string a in accs) Accessory(px, p, a, false);
            string[] body =
            {
                "body_" + sp + "_r_leg_front", "body_" + sp + "_l_leg_front", "body_" + sp + "_" + g + "_chest",
                "body_" + sp + "_r_arm", "body_" + sp + "_l_arm", "body_" + sp + "_r_hand", "body_" + sp + "_l_hand",
                "body_" + sp + "_" + g + "_head",
            };
            // Battered limbs go purple and red; a smashed face is a red mess without eyes.
            Color bruised = new Color(p.skin.r * 0.72f, p.skin.g * 0.42f, p.skin.b * 0.5f, 1f);
            foreach (string b in body)
            {
                int z = ZoneOf(sp, g, b);
                if ((missing & (1 << z)) != 0) continue;
                bool bad = (battered & (1 << z)) != 0 || (z == 0 && disfigured);
                Blend(px, Part(b), z == 0 && disfigured ? new Color(0.62f, 0.16f, 0.14f) : bad ? bruised : p.skin);
            }
            if (!disfigured && (missing & 1) == 0) Blend(px, Part("eyes"), p.eyes);
            foreach (string slot in UnderHair) { string w; if (worn.TryGetValue(slot, out w)) Blend(px, Part(w), Color.white); }
            foreach (string a in new[] { p.wings, p.snout, p.frills, p.tail, p.ears }) Accessory(px, p, a, true);
            if (sp == "human" || p.hair != "bald")
            {
                HairDef h = CrewCatalog.Instance.HairById(p.hair);
                if (h != null) Blend(px, Part(h.sprite), p.hairColor);
            }
            Accessory(px, p, p.horns, true);
            foreach (string slot in OverHair) { string w; if (worn.TryGetValue(slot, out w)) Blend(px, Part(w), Color.white); }
            if (missing != 0) CutLimbs(px, sp, g, missing);
            s = Make(px);
            cache[key] = s;
            return s;
        }

        /// <summary>
        /// Clears everything drawn where a lost limb was (clothes included), but not where it overlaps the chest,
        /// and leaves a dark red stump along the cut.
        /// </summary>
        static void CutLimbs(Color32[] px, string sp, string g, int missing)
        {
            bool[] mask = new bool[px.Length];
            Color32[] chest = Part("body_" + sp + "_" + g + "_chest");
            for (int z = 0; z < 6; z++)
            {
                if ((missing & (1 << z)) == 0) continue;
                foreach (string part in ZoneParts(sp, g, z))
                {
                    Color32[] m = Part(part);
                    if (m == null) continue;
                    for (int i = 0; i < m.Length && i < px.Length; i++)
                        if (m[i].a > 0 && (chest == null || chest[i].a == 0)) mask[i] = true;
                }
            }
            for (int i = 0; i < px.Length; i++)
            {
                if (!mask[i]) continue;
                int x = i % W, y = i / W;
                bool edge = false;
                for (int k = 0; k < 4 && !edge; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H || nx / 32 != x / 32) continue;
                    int j = ny * W + nx;
                    if (!mask[j] && px[j].a > 0) edge = true;
                }
                px[i] = edge ? new Color32(110, 8, 10, 255) : new Color32(0, 0, 0, 0);
            }
        }

        /// <summary>Cyborg or mech body strip from Resources/Characters.</summary>
        public static Sprite[] Body(string id)
        {
            Sprite[] s;
            if (cache.TryGetValue("body:" + id, out s)) return s;
            Color32[] px = Part(id);
            if (px == null) return null;
            s = Make((Color32[])px.Clone());
            cache["body:" + id] = s;
            return s;
        }

        static Sprite[] Make(Color32[] px)
        {
            Texture2D tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.SetPixels32(px);
            tex.Apply();
            Sprite[] s = new Sprite[4];
            for (int d = 0; d < 4; d++)
                s[d] = Sprite.Create(tex, new Rect(d * 32, 0, 32, 32), new Vector2(0.5f, 0.3f), 32f, 0, SpriteMeshType.FullRect);
            return s;
        }

        public static void ClearCache() { cache.Clear(); }
    }

    /// <summary>Visual of one crew member: body, held item, status icons, a light step bob and a soft shadow.</summary>
    public class PawnView : MonoBehaviour
    {
        public CrewMember Member;
        public StationSim Sim;
        SpriteRenderer body, shadow, held, status, wanted, alert, cuffs;
        static Sprite cuffSprite;
        Sprite[] frames;
        string appearance;
        float bob;
        public bool StepBob = true;

        public void Setup(CrewMember m, StationSim sim)
        {
            Member = m;
            Sim = sim;
            shadow = StationRenderer.NewSprite(transform, "Shadow", new Vector3(0f, -0.05f, 0f), StationRenderer.OrderPawns - 1);
            shadow.sprite = SpriteLibrary.Get("disc");
            shadow.color = new Color(0f, 0f, 0f, 0.3f);
            shadow.transform.localScale = new Vector3(0.55f, 0.18f, 1f);
            body = StationRenderer.NewSprite(transform, "Body", Vector3.zero, StationRenderer.OrderPawns);
            held = StationRenderer.NewSprite(body.transform, "Held", new Vector3(0.28f, 0.12f, -0.001f), StationRenderer.OrderPawns + 1);
            cuffs = StationRenderer.NewSprite(body.transform, "Cuffs", new Vector3(0f, -0.02f, -0.002f), StationRenderer.OrderPawns + 1);
            cuffs.enabled = false;
            held.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
            status = StationRenderer.NewSprite(transform, "Status", new Vector3(0f, 1.05f, 0f), StationRenderer.OrderMarkers);
            status.transform.localScale = new Vector3(0.8f, 0.8f, 1f);
            wanted = StationRenderer.NewSprite(transform, "Wanted", new Vector3(-0.35f, 0.95f, 0f), StationRenderer.OrderMarkers);
            wanted.sprite = SpriteLibrary.Get("status_full");
            wanted.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
            // BM alert: buckled to a chair, bed or table, or carried on someone's shoulders.
            alert = StationRenderer.NewSprite(transform, "Alert", new Vector3(0.42f, 0.95f, 0f), StationRenderer.OrderMarkers);
            alert.sprite = SpriteLibrary.Get("fx_alert_buckled");
            alert.transform.localScale = new Vector3(0.42f, 0.42f, 1f);
            Refresh();
        }

        void Refresh()
        {
            string key = (Member.BodySprite ?? "") + Member.Profile.AppearanceKey + Member.WornHash;
            if (key == appearance) return;
            frames = Member.BodySprite != null ? CharacterSprites.Body(Member.BodySprite) : null;
            if (frames == null) frames = CharacterSprites.ForCrew(Member);
            appearance = key;
        }

        float fall;          // 0 standing, 1 on the floor: eased so people topple instead of snapping
        int fallSide = 1;

        void LateUpdate()
        {
            if (Member == null) return;
            Refresh();
            float dt = Time.deltaTime;
            CrewMember carrier = Member.CarriedBy;
            if (carrier != null) transform.position = new Vector3(carrier.Position.x, carrier.Position.y + 0.25f, carrier.Position.y * 0.01f - 0.02f);
            else transform.position = new Vector3(Member.Position.x, Member.Position.y - 0.2f, Member.Position.y * 0.01f);
            body.sortingOrder = carrier != null ? StationRenderer.OrderPawns + 2 : StationRenderer.OrderPawns;
            shadow.enabled = carrier == null;
            // inside a machine, or out of the player's sight (fog of war: behind walls and shut doors)
            bool hidden = Member.InMachine != null || (Member != Sim.Player && !FogOfWar.Visible(carrier != null ? carrier.Position : Member.Position));
            body.enabled = !hidden;
            if (hidden) { shadow.enabled = false; held.enabled = false; alert.enabled = false; cuffs.enabled = false; status.enabled = false; wanted.enabled = false; return; }
            alert.enabled = Member.BuckledTo >= 0 || carrier != null;
            if (alert.enabled) alert.color = carrier != null ? new Color(1f, 0.8f, 0.4f) : Color.white;
            bool down = Member.Lying && !Member.IsSilicon && Member.BodySprite == null;
            if (down && fall <= 0f) fallSide = Member.HitDir.x < -0.1f ? -1 : 1;   // fall away from the blow
            fall = Mathf.MoveTowards(fall, down ? 1f : 0f, dt / (down ? 0.32f : 0.22f));
            float eased = down ? 1f - (1f - fall) * (1f - fall) : fall * fall;
            body.sprite = frames[fall > 0.5f ? 0 : Mathf.Clamp(Member.Facing, 0, 3)];
            float bounce = down && fall >= 1f ? 0f : Mathf.Sin(fall * Mathf.PI) * 0.04f;
            body.transform.localRotation = Quaternion.Euler(0f, 0f, -90f * eased * fallSide);

            // Attack lunge towards the target, a recoil for shots; the target flinches away and flashes.
            Vector2 offset = Vector2.zero;
            if (Member.AttackAnim > 0f)
            {
                float k = Mathf.Sin(Mathf.Clamp01(1f - Member.AttackAnim / 0.22f) * Mathf.PI);
                offset += Member.AttackDir * (Member.AttackRanged ? -0.06f : 0.2f) * k;
            }
            float hit = Member.HitAnim > 0f ? Mathf.Clamp01(Member.HitAnim / 0.3f) : 0f;
            if (hit > 0f)
            {
                offset += Member.HitDir * 0.12f * Mathf.Sin(hit * Mathf.PI);
                offset += new Vector2(Mathf.Sin(Time.time * 90f), 0f) * 0.025f * hit;
            }

            if (Member.JumpAnim > 0f) offset.y += Mathf.Sin(Mathf.Clamp01(1f - Member.JumpAnim / 0.4f) * Mathf.PI) * 0.32f;
            if (Member.Blocking) offset += StationSim.FacingVec(Member.Facing) * 0.04f;
            if (Sim != null && !Sim.Gravity && !StationSim.Magboots(Member) && !down)
                offset += new Vector2(Mathf.Sin(Time.time * 0.9f + Member.Id) * 0.04f, 0.08f + Mathf.Sin(Time.time * 1.7f + Member.Id) * 0.06f);   // floating

            // Colour: red flash on a hit; darker and breathing slowly in critical condition; grey when dead.
            Color c = Color.white;
            if (Member.Dead) c = new Color(0.55f, 0.52f, 0.52f);
            else if (Member.Critical)
            {
                float breath = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.2f);
                float v = Mathf.Lerp(0.62f, 0.45f, Member.CritProgress) + breath * 0.05f;
                c = new Color(v, v * 0.94f, v * 1.02f);
            }
            if (hit > 0f) c = Color.Lerp(c, new Color(1f, 0.35f, 0.32f), hit * 0.75f);
            if (Member.IsPlayer && Sim != null && Sim.AdminInvisible) c.a = 0.35f;
            body.color = c;

            bool moving = Member.Velocity.sqrMagnitude > 0.01f;
            if (moving && StepBob && !down) bob += dt * 11f;
            else bob = Mathf.MoveTowards(bob, Mathf.Round(bob / Mathf.PI) * Mathf.PI, dt * 6f);
            body.transform.localPosition = new Vector3(offset.x, (fall > 0f ? -0.1f * eased + bounce : Mathf.Abs(Mathf.Sin(bob)) * 0.05f) + offset.y, 0f);

            ItemEntity h = Member.HeldItem ?? Member.OtherHand;
            // Handcuffs on the wrists in front of the body; snapping shut (big, then tight, with a glint) when put on.
            bool cuffAnim = Member.CuffAnim > 0f;
            cuffs.enabled = (Member.Cuffed || cuffAnim) && Member.BodySprite == null && !Member.IsSilicon;
            if (cuffs.enabled)
            {
                if (cuffSprite == null)
                {
                    ItemDef cd = ContentDB.Instance.Items.Find(x => x.type == "/obj/item/restraints/handcuffs");
                    cuffSprite = cd != null ? ContentDB.Instance.ItemSprite(cd) : null;
                }
                cuffs.sprite = cuffSprite;
                float k = cuffAnim ? Mathf.Clamp01(Member.CuffAnim / 0.6f) : 0f;   // 1 at the start of the snap
                float s = Member.CuffAnimOff ? 0.42f + (1f - k) * 0.3f : 0.42f + k * k * 0.45f;
                cuffs.transform.localScale = new Vector3(s, s, 1f);
                cuffs.transform.localRotation = Quaternion.Euler(0f, 0f, cuffAnim ? Mathf.Sin(k * 18f) * 14f * k : 0f);
                int fc = Member.Facing;
                cuffs.transform.localPosition = new Vector3(fc == 2 ? 0.08f : fc == 3 ? -0.08f : 0f, fall > 0.5f ? 0.05f : -0.04f, fc == 1 ? 0.002f : -0.002f);
                cuffs.sortingOrder = fc == 1 ? StationRenderer.OrderPawns - 1 : StationRenderer.OrderPawns + 1;
                cuffs.color = Member.CuffAnimOff ? new Color(1f, 1f, 1f, k) : Color.Lerp(Color.white, new Color(1.6f, 1.6f, 1.8f), k);
            }
            held.enabled = h != null && fall < 0.3f && Member.BodySprite == null;
            if (held.enabled)
            {
                held.sprite = ContentDB.Instance.ItemSprite(h.Def);
                // In the hand, not floating beside the body: right hand when facing south, front hand sideways,
                // behind the body when facing north; small and swinging a little with the step.
                int f = Member.Facing;
                bool left = f == 3;
                bool gun = h.Def.kind == "gun";
                float step = Mathf.Sin(bob) * 0.02f;
                Vector3 hand = f == 0 ? new Vector3(-0.2f, -0.02f + step, -0.001f)
                             : f == 1 ? new Vector3(0.2f, 0.02f + step, 0.001f)
                             : new Vector3(left ? -0.14f : 0.14f, -0.0f + step, -0.001f);
                held.transform.localPosition = hand;
                held.transform.localScale = new Vector3(gun ? 0.55f : 0.5f, gun ? 0.55f : 0.5f, 1f);
                held.flipX = left;
                held.sortingOrder = f == 1 ? StationRenderer.OrderPawns - 1 : StationRenderer.OrderPawns + 1;
                float rot = 0f;
                if (gun && (Member.AimTimer > 0f || Member.AttackAnim > 0f))
                {
                    // Guns point where they are aimed; the barrel kicks with the recoil.
                    Vector2 a = Member.AimDir;
                    rot = Mathf.Atan2(a.y, Mathf.Abs(a.x)) * Mathf.Rad2Deg;
                    if (left) rot = -rot;
                    if (Member.AttackAnim > 0f) rot += (left ? -1f : 1f) * Mathf.Sin(Mathf.Clamp01(1f - Member.AttackAnim / 0.22f) * Mathf.PI) * 20f;
                }
                else if (Member.AttackAnim > 0f && !Member.AttackRanged)
                {
                    // Melee swing: the item sweeps through an arc.
                    float k = Mathf.Clamp01(1f - Member.AttackAnim / 0.22f);
                    rot = Mathf.Lerp(70f, -60f, k) * (left ? -1f : 1f);
                }
                held.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
            }

            string icon = null;
            if (Member.Cuffed) icon = "status_full";
            else if (Member.Stun > 0f) icon = "status_nopower";
            else if (Member.IsSilicon && (Member.Charge < 25f || Member.Integrity < 40f)) icon = "status_noinput";
            status.enabled = icon != null && !Member.Dead;
            if (icon != null) status.sprite = SpriteLibrary.Get(icon);

            bool showWanted = Sim != null && Sim.Player != null && Sim.IsSecurity(Sim.Player) && !Member.IsPlayer && Sim.IsWanted(Member);
            wanted.enabled = showWanted && (Time.time % 1f) < 0.7f;
        }
    }
}
