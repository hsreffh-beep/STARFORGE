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

        /// <summary>Sprites facing S, N, E, W. <paramref name="uniform"/> false shows casual clothes instead of the job outfit.</summary>
        public static Sprite[] Get(CharacterProfile p, JobDef job, bool uniform = true)
        {
            string key = p.AppearanceKey + (job != null ? job.id : "") + (uniform ? "u" : "c");
            Sprite[] s;
            if (cache.TryGetValue(key, out s)) return s;

            Color32[] px = new Color32[W * H];
            string sp = p.species;
            string g = p.female ? "f" : "m";
            string[] accs = { p.wings, p.tail, p.ears, p.snout, p.horns, p.frills };
            foreach (string a in accs) Accessory(px, p, a, false);
            string[] body =
            {
                "body_" + sp + "_r_leg_front", "body_" + sp + "_l_leg_front", "body_" + sp + "_" + g + "_chest",
                "body_" + sp + "_r_arm", "body_" + sp + "_l_arm", "body_" + sp + "_r_hand", "body_" + sp + "_l_hand",
                "body_" + sp + "_" + g + "_head",
            };
            foreach (string b in body) Blend(px, Part(b), p.skin);
            JobDef outfit = uniform ? job : CrewCatalog.Instance.Job("assistant");
            if (outfit != null)
            {
                Blend(px, Part(outfit.uniform), Color.white);
                Blend(px, Part(outfit.shoes), Color.white);
            }
            Blend(px, Part("eyes"), p.eyes);
            foreach (string a in new[] { p.snout, p.frills, p.tail, p.ears }) Accessory(px, p, a, true);
            if (sp == "human" || p.hair != "bald")
            {
                HairDef h = CrewCatalog.Instance.HairById(p.hair);
                if (h != null) Blend(px, Part(h.sprite), p.hairColor);
            }
            Accessory(px, p, p.horns, true);
            if (uniform && job != null) Blend(px, Part(job.hat), Color.white);
            s = Make(px);
            cache[key] = s;
            return s;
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
        SpriteRenderer body, shadow, held, status, wanted;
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
            held.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
            status = StationRenderer.NewSprite(transform, "Status", new Vector3(0f, 1.05f, 0f), StationRenderer.OrderMarkers);
            status.transform.localScale = new Vector3(0.8f, 0.8f, 1f);
            wanted = StationRenderer.NewSprite(transform, "Wanted", new Vector3(-0.35f, 0.95f, 0f), StationRenderer.OrderMarkers);
            wanted.sprite = SpriteLibrary.Get("status_full");
            wanted.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
            Refresh();
        }

        void Refresh()
        {
            string key = (Member.BodySprite ?? "") + Member.Profile.AppearanceKey;
            if (key == appearance) return;
            frames = Member.BodySprite != null ? CharacterSprites.Body(Member.BodySprite) : null;
            if (frames == null) frames = CharacterSprites.Get(Member.Profile, Member.Job);
            appearance = key;
        }

        void LateUpdate()
        {
            if (Member == null) return;
            Refresh();
            transform.position = new Vector3(Member.Position.x, Member.Position.y - 0.2f, Member.Position.y * 0.01f);
            bool down = Member.Dead || Member.Critical || (Member.Stun > 0f && !Member.IsSilicon);
            body.sprite = frames[down ? 0 : Mathf.Clamp(Member.Facing, 0, 3)];
            body.transform.localRotation = down ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;
            body.color = Member.Dead ? new Color(0.65f, 0.6f, 0.6f) : Color.white;
            bool moving = Member.Velocity.sqrMagnitude > 0.01f;
            if (moving && StepBob && !down) bob += Time.deltaTime * 11f;
            else bob = Mathf.MoveTowards(bob, Mathf.Round(bob / Mathf.PI) * Mathf.PI, Time.deltaTime * 6f);
            body.transform.localPosition = new Vector3(0f, down ? -0.1f : Mathf.Abs(Mathf.Sin(bob)) * 0.05f, 0f);

            ItemEntity h = Member.HeldItem ?? Member.OtherHand;
            held.enabled = h != null && !down && Member.BodySprite == null;
            if (held.enabled)
            {
                held.sprite = ContentDB.Instance.ItemSprite(h.Def);
                bool left = Member.Facing == 3;
                held.transform.localPosition = new Vector3(left ? -0.28f : 0.28f, 0.1f, -0.001f);
                held.sortingOrder = Member.Facing == 1 ? StationRenderer.OrderPawns - 1 : StationRenderer.OrderPawns + 1;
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
