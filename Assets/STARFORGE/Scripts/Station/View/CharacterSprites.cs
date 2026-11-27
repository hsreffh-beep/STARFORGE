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
        /// <summary>Exosuits (Ripley...) are drawn this much bigger than a person: a 32 px mech beside a 32 px human reads as a toy.</summary>
        public const float MechScale = 1.3f;
        static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();
        static readonly Dictionary<string, Color32[]> parts = new Dictionary<string, Color32[]>();
        const int W = 128, H = 32;

        static Color32[] Part(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Color32[] px;
            if (parts.TryGetValue(name, out px)) return px;
            Texture2D t = name.StartsWith(TexturePack.WornPrefix, System.StringComparison.Ordinal)
                ? TexturePack.Texture("worn", name.Substring(TexturePack.WornPrefix.Length))
                : TexturePack.Texture("part", name) ?? Resources.Load<Texture2D>("Characters/" + name);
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

        /// <summary>A worn layer, "sprite" or "sprite#RRGGBB" for painted clothes (BM atom colour multiplies the icon).</summary>
        static void BlendWorn(Color32[] dst, string w)
        {
            int k = w.IndexOf('#');
            Color tint = Color.white;
            if (k >= 0 && !ColorUtility.TryParseHtmlString(w.Substring(k), out tint)) tint = Color.white;
            Blend(dst, Part(k >= 0 ? w.Substring(0, k) : w), tint);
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

        /// <summary>The pixels of one body zone (its part sprites' alpha); the chest is what no other zone covers.</summary>
        static Color32[] ZoneMask(string sp, string g, int z)
        {
            Color32[] m = new Color32[W * H];
            if (z == 1)
            {
                Color32[] chest = Part("body_" + sp + "_" + g + "_chest");
                if (chest != null) System.Array.Copy(chest, m, m.Length);
                return m;
            }
            foreach (string part in ZoneParts(sp, g, z))
            {
                Color32[] s = Part(part);
                if (s == null) continue;
                for (int i = 0; i < m.Length; i++) if (s[i].a > m[i].a) m[i] = s[i];
            }
            return m;
        }

        static void BlendMatrixMasked(Color32[] dst, Color32[] src, Color32[] mask, Color c1, Color c2, Color c3)
        {
            if (src == null || mask == null) return;
            for (int i = 0; i < dst.Length; i++)
            {
                Color32 s = src[i];
                if (s.a == 0 || mask[i].a == 0) continue;
                float r = s.r / 255f, g = s.g / 255f, b = s.b / 255f;
                Over(dst, i, (c1.r * r + c2.r * g + c3.r * b) * 255f, (c1.g * r + c2.g * g + c3.g * b) * 255f, (c1.b * r + c2.b * g + c3.b * b) * 255f, s.a / 255f * (mask[i].a / 255f));
            }
        }

        /// <summary>Two eye colours: in each 32 px facing, the half on the viewer's left is the right eye.</summary>
        static void BlendEyes(Color32[] dst, Color32[] src, Color left, Color right)
        {
            if (src == null) return;
            for (int i = 0; i < dst.Length; i++)
            {
                Color32 s = src[i];
                if (s.a == 0) continue;
                Color c = (i % W) % 32 < 16 ? right : left;
                Over(dst, i, s.r * c.r, s.g * c.g, s.b * c.b, s.a / 255f);
            }
        }

        static void Underlayer(Color32[] px, AppearanceDef d, Color c)
        {
            if (d == null) return;
            Blend(px, Part(d.sprite), d.color ? c : Color.white);
        }

        /// <summary>Hair with BM's gradient: the gradient icon's alpha mixes the second colour in.</summary>
        static void BlendHair(Color32[] dst, Color32[] src, Color c, Color32[] grad, Color c2)
        {
            if (src == null) return;
            for (int i = 0; i < dst.Length; i++)
            {
                Color32 s = src[i];
                if (s.a == 0) continue;
                Color t = c;
                if (grad != null && i < grad.Length && grad[i].a > 0) t = Color.Lerp(c, c2, grad[i].a / 255f);
                Over(dst, i, s.r * t.r, s.g * t.g, s.b * t.b, s.a / 255f);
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
            Color c1 = p.mutant1, c2 = p.mutant2, c3 = p.mutant3;
            if (p.advancedColors)
            {
                // each part in its own colours (BM advanced colours)
                switch (a.group)
                {
                    case "tails": c1 = p.tailColor1; c2 = p.tailColor2; break;
                    case "ears": c1 = p.earsColor1; c2 = p.earsColor2; break;
                    case "snouts": c1 = p.snoutColor1; c2 = p.snoutColor2; break;
                    case "wings": c1 = c2 = p.wingsColor; break;
                    case "horns": c3 = p.hornsColor; c1 = p.hornsColor; break;
                }
            }
            if (a.matrixed) BlendMatrix(px, Part(part), c1, c2, c3);
            else Blend(px, Part(part), a.group == "horns" ? c3 : c1);
        }

        /// <summary>BM overlay order: under the hair, then mask and head above it.</summary>
        static readonly string[] UnderHair = { "uniform", "blood_uniform", "feet", "blood_feet", "gloves", "blood_hands", "ears", "suit", "blood_suit", "eyes", "belt", "neck", "back", "lewd_tie_body", "lewd_tie_groin", "lewd_tie_legs", "lewd_tie_arms" };   // BM NECK_LAYER: over the belt, under the back
        static readonly string[] OverHair = { "mask", "head", "blood_head" };

        /// <summary>Sprites facing S, N, E, W for the editor preview. <paramref name="uniform"/> false shows casual clothes instead of the job outfit.</summary>
        public static Sprite[] Get(CharacterProfile p, JobDef job, bool uniform = true) { return Get(p, job, uniform, null); }

        /// <summary>The outfit, then these items (the loadout, the one being tried on) over it in their own slots.</summary>
        public static Sprite[] Get(CharacterProfile p, JobDef job, bool uniform, IEnumerable<string> over)
        {
            JobDef outfit = uniform ? job : CrewCatalog.Instance.Job("assistant");
            Dictionary<string, string> worn = new Dictionary<string, string>();
            if (outfit != null)
                foreach (OutfitItem o in outfit.outfit)
                {
                    ItemDef d = ContentDB.Instance.Item(o.type);
                    if (d != null && !string.IsNullOrEmpty(d.worn)) worn[o.slot] = d.worn;
                }
            if (over != null)
                foreach (string t in over)
                {
                    ItemDef d = t != null ? ContentDB.Instance.Item(t) : null;
                    if (d != null && !string.IsNullOrEmpty(d.worn) && !string.IsNullOrEmpty(d.slot)) worn[d.slot] = d.worn;
                }
            return Compose(p, worn);
        }

        /// <summary>A body dressed in these items (their worn sprites in their slots): NPC beasts drawn as people.</summary>
        public static Sprite[] Dressed(CharacterProfile p, params string[] itemTypes)
        {
            Dictionary<string, string> worn = new Dictionary<string, string>();
            foreach (string t in itemTypes)
            {
                ItemDef d = ContentDB.Instance.Item(t);
                if (d == null || string.IsNullOrEmpty(d.worn)) continue;
                string w = d.worn;
                int slash = w.LastIndexOf('/'), us = w.LastIndexOf('_');
                string slot = w.StartsWith(TexturePack.WornPrefix, System.StringComparison.Ordinal) && !string.IsNullOrEmpty(d.slot)
                    ? d.slot : slash >= 0 && us > slash ? w.Substring(slash + 1, us - slash - 1) : "uniform";
                worn[slot] = w;
            }
            return Compose(p, worn);
        }

        static Sprite[] ashWalker;

        /// <summary>BM ash walker: a lizard in the tribe's gladiator wraps, bone armour and a skull helmet.</summary>
        public static Sprite[] AshWalker
        {
            get
            {
                if (ashWalker != null) return ashWalker;
                CharacterProfile p = CharacterProfile.Random(new System.Random(4242), CrewCatalog.Instance);
                p.species = "lizard";
                p.skin = new Color(0.42f, 0.5f, 0.28f);
                p.mutant1 = p.skin; p.mutant2 = new Color(0.78f, 0.72f, 0.55f); p.mutant3 = new Color(0.3f, 0.25f, 0.2f);
                p.hair = "bald"; p.underwear = ""; p.undershirt = ""; p.socks = "";
                foreach (AccessoryDef a in ContentDB.Instance.Accessories)
                {
                    if (a.group == "tails" && string.IsNullOrEmpty(p.tail) && a.name.ToLower().Contains("smooth")) p.tail = a.id;
                    if (a.group == "snouts" && string.IsNullOrEmpty(p.snout) && a.name.ToLower().Contains("round")) p.snout = a.id;
                    if (a.group == "horns" && string.IsNullOrEmpty(p.horns)) p.horns = a.id;
                }
                ashWalker = Dressed(p, "/obj/item/clothing/under/costume/gladiator/ash_walker", "/obj/item/clothing/suit/armor/bone", "/obj/item/clothing/head/helmet/skull", "/obj/item/spear/bonespear");
                return ashWalker;
            }
        }

        /// <summary>A crew member as they are dressed right now: take the jumpsuit off and the body shows.</summary>
        public static Sprite[] ForCrew(CrewMember c) { return ForCrew(c, null, null); }

        /// <summary>Trying something on: the crew member as they would look with <paramref name="item"/> worn in
        /// <paramref name="slot"/> (the wardrobe panel's preview while an item that fits is held over a slot).</summary>
        public static Sprite[] ForCrew(CrewMember c, string slot, ItemEntity item)
        {
            Dictionary<string, string> worn = new Dictionary<string, string>();
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn)
            {
                ItemEntity e = kv.Value;
                if (e == null || string.IsNullOrEmpty(e.Def.worn)) continue;
                if (kv.Key == "mask" && e.On) continue;   // pushed down off the face
                worn[kv.Key] = (e.Rolled && !string.IsNullOrEmpty(e.Def.wornAlt) ? e.Def.wornAlt : e.Def.worn) + (e.Tinted ? "#" + ColorUtility.ToHtmlStringRGB(e.Tint) : "");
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
            if (slot != null && item != null && !string.IsNullOrEmpty(item.Def.worn)) worn[slot] = item.Def.worn;
            if (c.BloodyHands) worn["blood_hands"] = "fx_bloodyhands";
            // ERP rope ties (WhiteMoon shibari), tinted with the rope colour
            for (int i = 0; i < AdultCatalog.TieBits.Length; i++)
                if ((c.LewdTies & AdultCatalog.TieBits[i]) != 0) worn[AdultCatalog.TieSlots[i]] = AdultCatalog.ArtFolder + AdultCatalog.TieSprites[i] + AdultCatalog.RopeTint;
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

        public static Sprite[] AnatomyPreview(CharacterProfile p, bool aroused)
        {
            return Compose(p, new Dictionary<string, string>(), anatomyPreview: p.age >= 18 ? (aroused ? 2 : 1) : 0);
        }

        static Sprite[] Compose(CharacterProfile p, Dictionary<string, string> worn, int missing = 0, int battered = 0, bool disfigured = false, int anatomyPreview = 0)
        {
            System.Text.StringBuilder kb = new System.Text.StringBuilder(p.AppearanceKey);
            kb.Append("|m").Append(missing).Append("|b").Append(battered).Append(disfigured ? "|d" : "");
            if (anatomyPreview > 0)
                kb.Append("|anatomy:").Append(anatomyPreview).Append(':').Append(p.genitalStyle).Append(':')
                    .Append(p.genitalSize).Append(':').Append(p.chestSize).Append(':').Append(p.bellySize)
                    .Append(':').Append(p.hipsSize).Append(':').Append(p.penisType).Append(':').Append(p.vulvaType)
                    .Append(':').Append(p.breastShape).Append(':').Append(p.testicles ? p.testicleSize : -1).Append(':')
                    .Append(ColorUtility.ToHtmlStringRGB(p.customAnatomyColor ? p.anatomyColor : p.skin));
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
                string brand = z >= 2 && p.limbs != null && z - 2 < p.limbs.Length ? p.limbs[z - 2] : null;
                if (!string.IsNullOrEmpty(brand)) { Blend(px, Part(b), CharacterProfile.ProsthesisColor(brand)); continue; }   // a prosthesis: plating, no bruises
                Blend(px, Part(b), z == 0 && disfigured ? new Color(0.62f, 0.16f, 0.14f) : bad ? bruised : p.skin);
            }
            // BM body markings (colour-matrixed, on the skin), then underwear under the clothes (BODY_LAYER)
            AppearanceDef mk = AppearanceDB.Find(AppearanceDB.Markings, p.marking);
            if (mk != null) BlendMatrix(px, Part(p.female && !string.IsNullOrEmpty(mk.spriteF) ? mk.spriteF : mk.sprite), p.mutant1, p.mutant2, p.mutant3);
            // per-part markings and tattoos: the marking's picture kept to that part's own pixels
            if (p.markings != null)
                foreach (MarkingEntry me in p.markings)
                {
                    AppearanceDef md = AppearanceDB.Find(AppearanceDB.Markings, me.id);
                    if (md == null) continue;
                    int mz = System.Array.IndexOf(StationSim.Zones, me.zone);
                    if (mz < 0 || (missing & (1 << mz)) != 0) continue;
                    if (mz >= 2 && p.limbs != null && mz - 2 < p.limbs.Length && !string.IsNullOrEmpty(p.limbs[mz - 2])) continue;   // not on plating
                    Color32[] mask = ZoneMask(sp, g, mz);
                    BlendMatrixMasked(px, Part(p.female && !string.IsNullOrEmpty(md.spriteF) ? md.spriteF : md.sprite), mask, me.color, me.color2, me.color3);
                }
            if (!disfigured && (missing & 1) == 0)
            {
                if (p.heterochromia) BlendEyes(px, Part("eyes"), p.eyes, p.eyesRight);
                else Blend(px, Part("eyes"), p.eyes);
            }
            if (anatomyPreview > 0) DrawPreviewAnatomy(px, p, anatomyPreview == 2);
            else
            {
                Underlayer(px, AppearanceDB.Find(AppearanceDB.Socks, p.socks), p.socksColor);
                Underlayer(px, AppearanceDB.Find(AppearanceDB.Underwear, p.underwear), p.underwearColor);
                Underlayer(px, AppearanceDB.Find(AppearanceDB.Undershirt, p.undershirt), p.undershirtColor);
            }
            foreach (string slot in UnderHair) { string w; if (worn.TryGetValue(slot, out w)) BlendWorn(px, w); }
            foreach (string a in new[] { p.wings, p.snout, p.frills, p.tail, p.ears }) Accessory(px, p, a, true);
            AppearanceDef fh = AppearanceDB.Find(AppearanceDB.Facial, p.facial);
            if (fh != null && (missing & 1) == 0 && !worn.ContainsKey("mask")) Blend(px, Part(fh.sprite), p.facialMatchHair ? p.hairColor : p.facialColor);
            if (sp == "human" || p.hair != "bald")
            {
                HairDef h = CrewCatalog.Instance.HairById(p.hair);
                AppearanceDef gr = AppearanceDB.Find(AppearanceDB.Gradients, p.gradient);
                if (h != null) BlendHair(px, Part(h.sprite), p.hairColor, gr != null ? Part(gr.sprite) : null, p.gradientColor);
            }
            Accessory(px, p, p.horns, true);
            foreach (string slot in OverHair) { string w; if (worn.TryGetValue(slot, out w)) BlendWorn(px, w); }
            if (missing != 0) CutLimbs(px, sp, g, missing);
            s = Make(px);
            cache[key] = s;
            return s;
        }

        /// <summary>
        /// Clears everything drawn where a lost limb was (clothes included), but not where it overlaps the chest,
        /// and leaves a dark red stump along the cut.
        /// </summary>
        static void DrawPreviewAnatomy(Color32[] px, CharacterProfile p, bool aroused)
        {
            int chest = Mathf.Clamp(p.chestSize, 0, 4), belly = Mathf.Clamp(p.bellySize, 0, 4);
            int hips = Mathf.Clamp(p.hipsSize, 0, 4), size = Mathf.Clamp(p.genitalSize, 0, 4);
            Color intimate = p.customAnatomyColor ? p.anatomyColor : p.skin;
            string breasts = AdultCatalog.Pick(AdultCatalog.BreastShapes, p.breastShape);
            string penis = AdultCatalog.Pick(AdultCatalog.PenisTypes, p.penisType);
            string vulva = AdultCatalog.Pick(AdultCatalog.VulvaTypes, p.vulvaType);

            if (chest > 0) PreviewLayer(px, Variant("chest", breasts, "pair") + "/" + chest, "breasts_" + breasts, chest - 1, p.skin);
            if (belly > 0) PreviewLayer(px, "belly/" + belly, "belly", belly - 1, p.skin);
            if (hips > 0) PreviewLayer(px, "hips/" + hips, "butt", hips - 1, p.skin);
            string state = aroused ? "/aroused/" : "/neutral/";
            if (p.genitalStyle == 2 || p.genitalStyle == 3)
                PreviewLayer(px, Variant("vulva", vulva, "human") + state + size, "vulva_" + vulva, aroused ? 1 : 0,
                    aroused ? Color.Lerp(intimate, new Color(0.66f, 0.28f, 0.32f), 0.25f) : intimate);
            if (p.genitalStyle == 1 || p.genitalStyle == 3)
            {
                if (p.testicles)
                {
                    int balls = Mathf.Clamp(p.testicleSize, 0, 4);
                    PreviewLayer(px, "testicles/" + balls, "testicles", balls, intimate);
                }
                PreviewLayer(px, Variant("penis", penis, "human") + state + size, "penis_" + penis, (aroused ? 5 : 0) + size, intimate);
            }
        }

        /// <summary>Texture pack key prefix: "penis" for the default variant (the old keys), "penis/knotted" for the others.</summary>
        static string Variant(string part, string id, string standard)
        {
            return id == standard ? part : part + "/" + id;
        }

        /// <summary>
        /// One anatomy layer (S, N, E, W; greyscale, tinted): the texture pack's "preview" binding if there is one,
        /// otherwise row <paramref name="row"/> of the WhiteMoon sheet Characters/adult_wm/&lt;sheet&gt;.
        /// </summary>
        static void PreviewLayer(Color32[] px, string packId, string sheet, int row, Color tint)
        {
            Texture2D texture = TexturePack.Texture("preview", packId);
            Blend(px, texture != null ? texture.GetPixels32() : SheetRow(sheet, row), tint);
        }

        static readonly Dictionary<string, Color32[][]> sheets = new Dictionary<string, Color32[][]>();

        /// <summary>One 128×32 row of a sheet (rows counted from the top of the PNG), or null.</summary>
        static Color32[] SheetRow(string sheet, int row)
        {
            Color32[][] rows;
            if (!sheets.TryGetValue(sheet, out rows))
            {
                rows = null;
                Texture2D t = Resources.Load<Texture2D>("Characters/" + AdultCatalog.ArtFolder + sheet);
                if (t != null && t.width == W && t.height >= H && t.height % H == 0)
                {
                    try
                    {
                        Color32[] all = t.GetPixels32();
                        int n = t.height / H;
                        rows = new Color32[n][];
                        for (int r = 0; r < n; r++)
                        {
                            rows[r] = new Color32[W * H];
                            System.Array.Copy(all, (t.height - H * (r + 1)) * W, rows[r], 0, W * H);   // GetPixels32 starts at the bottom row
                        }
                    }
                    catch (UnityException) { rows = null; Debug.LogWarning("STARFORGE: Characters/" + AdultCatalog.ArtFolder + sheet + " is not readable"); }
                }
                else if (t == null) Debug.LogWarning("STARFORGE: Characters/" + AdultCatalog.ArtFolder + sheet + " is missing");
                sheets[sheet] = rows;
            }
            return rows != null && row >= 0 && row < rows.Length ? rows[row] : null;
        }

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

        /// <summary>The emissive pixels of a person: glowing eyes, and the markings when "allow glow" is on; null when none.</summary>
        public static Sprite[] Glow(CharacterProfile p)
        {
            if (p == null || (!p.eyeGlow && !p.allowGlow)) return null;
            string key = "glow|" + p.AppearanceKey + (p.eyeGlow ? "|e" : "") + (p.allowGlow ? "|m" : "");
            Sprite[] s;
            if (cache.TryGetValue(key, out s)) return s;
            Color32[] px = new Color32[W * H];
            if (p.allowGlow)
            {
                string sp = CrewCatalog.BodyOf(p.species);
                string g = p.female ? "f" : "m";
                AppearanceDef mk = AppearanceDB.Find(AppearanceDB.Markings, p.marking);
                if (mk != null) BlendMatrix(px, Part(p.female && !string.IsNullOrEmpty(mk.spriteF) ? mk.spriteF : mk.sprite), p.mutant1, p.mutant2, p.mutant3);
                if (p.markings != null)
                    foreach (MarkingEntry me in p.markings)
                    {
                        AppearanceDef md = AppearanceDB.Find(AppearanceDB.Markings, me.id);
                        int mz = System.Array.IndexOf(StationSim.Zones, me.zone);
                        if (md == null || mz < 0) continue;
                        BlendMatrixMasked(px, Part(p.female && !string.IsNullOrEmpty(md.spriteF) ? md.spriteF : md.sprite), ZoneMask(sp, g, mz), me.color, me.color2, me.color3);
                    }
            }
            if (p.eyeGlow)
            {
                if (p.heterochromia) BlendEyes(px, Part("eyes"), p.eyes, p.eyesRight);
                else Blend(px, Part("eyes"), p.eyes);
            }
            bool any = false;
            for (int i = 0; i < px.Length && !any; i++) any = px[i].a > 0;
            s = any ? Make(px) : null;
            cache[key] = s;
            return s;
        }
    }

    /// <summary>BM in-hand sprites (Tools/import_inhands.py): per item, a 4-direction strip for each hand.</summary>
    public static class Inhands
    {
#pragma warning disable 0649   // filled by JsonUtility
        [System.Serializable] class Strip { public int sheet, x, y; }
        [System.Serializable] class Entry { public string type; public int l, r, lOn = -1, rOn = -1; }   // lOn/rOn: switched on (energy blades, telescopic batons)
        [System.Serializable] class FileData { public int sheets; public Strip[] strips = new Strip[0]; public Entry[] items = new Entry[0]; }
#pragma warning restore 0649
        static Dictionary<string, Entry> byType;
        static Strip[] strips;
        static Texture2D[] sheets;
        static readonly Dictionary<int, Sprite[]> cache = new Dictionary<int, Sprite[]>();

        static void Load()
        {
            byType = new Dictionary<string, Entry>();
            TextAsset t = Resources.Load<TextAsset>("Data/inhands");
            if (t == null) { strips = new Strip[0]; sheets = new Texture2D[0]; return; }
            FileData d = JsonUtility.FromJson<FileData>(t.text);
            strips = d.strips;
            sheets = new Texture2D[d.sheets];
            for (int i = 0; i < sheets.Length; i++)
            {
                sheets[i] = Resources.Load<Texture2D>("Characters/inhands_" + i);
                if (sheets[i] != null) { sheets[i].filterMode = FilterMode.Point; sheets[i].wrapMode = TextureWrapMode.Clamp; }
            }
            foreach (Entry e in d.items) byType[e.type] = e;
        }

        public static bool Has(ItemDef d)
        {
            if (byType == null) Load();
            return d != null && (byType.ContainsKey(d.type) || TexturePack.Has("left", d.type) || TexturePack.Has("right", d.type)
                || TexturePack.Has("left_on", d.type) || TexturePack.Has("right_on", d.type));
        }

        /// <summary>S, N, E, W sprites of the item in the left or right hand; null when BM has none.</summary>
        public static Sprite[] Get(ItemDef d, bool left) { return Get(d, left, false); }

        /// <summary>The same, switched on when BM has an "on" in-hand look for it (Tools/toggle_states.py).</summary>
        public static Sprite[] Get(ItemDef d, bool left, bool on)
        {
            if (byType == null) Load();
            if (d == null) return null;
            Sprite[] overrideSprites = TexturePack.InHand(d.type, left, on);
            if (overrideSprites != null) return overrideSprites;
            if (!byType.TryGetValue(d.type, out Entry e)) return null;
            int id = on && e.lOn >= 0 && e.rOn >= 0 ? (left ? e.lOn : e.rOn) : left ? e.l : e.r;
            Sprite[] s;
            if (cache.TryGetValue(id, out s)) return s;
            if (id < 0 || id >= strips.Length) return null;
            Strip st = strips[id];
            Texture2D tex = st.sheet < sheets.Length ? sheets[st.sheet] : null;
            if (tex == null) return null;
            s = new Sprite[4];
            for (int k = 0; k < 4; k++)
                s[k] = Sprite.Create(tex, new Rect(st.x + k * 32, st.y, 32, 32), new Vector2(0.5f, 0.3f), 32f, 0, SpriteMeshType.FullRect);
            cache[id] = s;
            return s;
        }
    }

    /// <summary>Visual of one crew member: body, held item, status icons, a light step bob and a soft shadow.</summary>
    public class PawnView : MonoBehaviour
    {
        public CrewMember Member;
        public StationSim Sim;
        SpriteRenderer body, shadow, status, wanted, alert, cuffs, flames, flameGlow, eyeGlow;
        readonly SpriteRenderer[] hands = new SpriteRenderer[2];   // left, right
        static Sprite cuffSprite;
        Sprite[] frames;
        string appearance;
        float bob;
        public bool StepBob = true;
        /// <summary>Eyes catch the light in the dark (the setting): two faint dots of the eye colour, brighter the darker
        /// it is; none from behind, with eyes shut (lying down) or gone.</summary>
        public static bool EyeGlow = true;
        SpriteRenderer eyeL, eyeR;
        SpriteRenderer lidL, lidR, faceFx;
        float nextBlink = -1f, blinkEnd;
        static Sprite pixel;

        /// <summary>WhiteMoon: the eyes blink (tg eyelid animation: a blink every few seconds, both lids at once) and the
        /// face shows its emote overlays (emote_visuals.dmi: blush, tears, sigh) facing the way the person faces.</summary>
        void UpdateFace()
        {
            CrewMember m = Member;
            bool face = m.Profile != null && m.BodySprite == null && !m.IsSilicon && !m.Dead && !m.Lying && m.Facing != 1;
            if (lidL == null)
            {
                if (pixel == null) { Texture2D t = new Texture2D(1, 1); t.SetPixel(0, 0, Color.white); t.filterMode = FilterMode.Point; t.Apply(); pixel = Sprite.Create(t, new Rect(0, 0, 1, 1), new Vector2(0f, 0f), 32f); }
                lidL = StationRenderer.NewSprite(body.transform, "LidL", Vector3.zero, StationRenderer.OrderPawns + 1);
                lidR = StationRenderer.NewSprite(body.transform, "LidR", Vector3.zero, StationRenderer.OrderPawns + 1);
                lidL.sprite = lidR.sprite = pixel;
                faceFx = StationRenderer.NewSprite(body.transform, "FaceFx", new Vector3(0f, 0.2f, -0.003f), StationRenderer.OrderPawns + 1);
            }
            float now = Time.time;
            if (nextBlink < 0f) nextBlink = now + 1f + Random.value * 4f;
            if (now >= nextBlink) { blinkEnd = now + 0.13f; nextBlink = now + 2.5f + Random.value * 4.5f; }
            bool shut = face && now < blinkEnd && !m.OrganMissing[StationSim.Eyes];
            lidL.enabled = shut;
            lidR.enabled = shut && m.Facing == 0;
            if (shut)
            {
                Color skin = m.Profile.skin * 0.92f;
                skin.a = 1f;
                lidL.color = lidR.color = skin;
                // the eye pixels of a 32 px body (pivot 0.5, 0.3): row 22, columns 14 and 17 from the front
                float y = 22f / 32f - 0.3f;
                if (m.Facing == 0) { lidL.transform.localPosition = new Vector3(-2f / 32f, y, -0.005f); lidR.transform.localPosition = new Vector3(1f / 32f, y, -0.005f); }
                else lidL.transform.localPosition = new Vector3((m.Facing == 2 ? 2f : -3f) / 32f, y, -0.005f);
            }
            float sim = Sim != null ? Sim.Elapsed : 0f;
            string fx = !face ? null : sim < m.TearsUntil ? "tears" : sim < m.BlushUntil ? "blush" : sim < m.SighUntil ? "sigh" : null;
            faceFx.enabled = fx != null;
            if (fx != null)
            {
                faceFx.sprite = SpriteLibrary.Frame("emote_" + fx + "_" + Mathf.Clamp(m.Facing, 0, 3), now);
                faceFx.color = fx == "blush" ? new Color(1f, 0.55f, 0.65f, 0.85f) : fx == "tears" ? new Color(0.45f, 0.8f, 0.95f, 0.95f) : new Color(1f, 1f, 1f, 0.8f);
            }
        }

        void UpdateEyeGlow()
        {
            CrewMember m = Member;
            bool show = EyeGlow && m.Profile != null && m.BodySprite == null && !m.IsSilicon && !m.Dead && !m.Lying && m.Facing != 1
                        && !m.OrganMissing[StationSim.Eyes] && StationRenderer.Current != null && FogOfWar.Visible(m.Position);
            float dark = show ? Mathf.Clamp01(1f - StationRenderer.Current.BrightnessAt(m.Position) * 2.2f) : 0f;
            if (dark <= 0.02f) { if (eyeL != null) { eyeL.enabled = false; eyeR.enabled = false; } return; }
            if (eyeL == null)
            {
                Shader a = Resources.Load<Shader>("Shaders/Additive");
                Material mat = a != null ? new Material(a) : null;
                eyeL = StationRenderer.NewSprite(body.transform, "EyeL", Vector3.zero, StationRenderer.OrderPawns + 3);
                eyeR = StationRenderer.NewSprite(body.transform, "EyeR", Vector3.zero, StationRenderer.OrderPawns + 3);
                foreach (SpriteRenderer e in new[] { eyeL, eyeR }) { e.sprite = SpriteLibrary.Get("glow"); if (mat != null) e.sharedMaterial = mat; e.transform.localScale = Vector3.one * 0.09f; }
            }
            // the eye pixels of a 32 px body (pivot at 0.5, 0.3): row 22-23, columns 14 and 17 from the front, one eye from the side
            float y = 22.5f / 32f - 0.3f;
            Color cl = m.Profile.eyes, cr = m.Profile.heterochromia ? m.Profile.eyesRight : m.Profile.eyes;
            float a2 = 0.25f + 0.65f * dark;
            cl.a = a2; cr.a = a2;
            if (m.Facing == 0)
            {
                eyeL.enabled = eyeR.enabled = true;
                eyeL.transform.localPosition = new Vector3(-1.5f / 32f, y, -0.004f);
                eyeR.transform.localPosition = new Vector3(1.5f / 32f, y, -0.004f);
                eyeL.color = cl; eyeR.color = cr;
            }
            else
            {
                eyeL.enabled = true; eyeR.enabled = false;
                eyeL.transform.localPosition = new Vector3((m.Facing == 2 ? 2.5f : -2.5f) / 32f, y, -0.004f);
                eyeL.color = m.Facing == 2 ? cr : cl;
            }
        }

        public void Setup(CrewMember m, StationSim sim)
        {
            Member = m;
            Sim = sim;
            shadow = StationRenderer.NewSprite(transform, "Shadow", new Vector3(0f, -0.05f, 0f), StationRenderer.OrderPawns - 1);
            shadow.sprite = SpriteLibrary.Get("disc");
            shadow.color = new Color(0f, 0f, 0f, 0.3f);
            shadow.transform.localScale = new Vector3(0.55f, 0.18f, 1f);
            body = StationRenderer.NewSprite(transform, "Body", Vector3.zero, StationRenderer.OrderPawns);
            hands[0] = StationRenderer.NewSprite(body.transform, "HeldL", Vector3.zero, StationRenderer.OrderPawns + 1);
            hands[1] = StationRenderer.NewSprite(body.transform, "HeldR", Vector3.zero, StationRenderer.OrderPawns + 1);
            cuffs = StationRenderer.NewSprite(body.transform, "Cuffs", new Vector3(0f, -0.02f, -0.002f), StationRenderer.OrderPawns + 1);
            cuffs.enabled = false;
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
        UnityEngine.Rendering.SortingGroup rideGroup;
        int fallSide = 1;

        void LateUpdate()
        {
            HangWatch.Stage = "CharacterSprites.LateUpdate";
            if (Member == null) return;
            Refresh();
            float dt = Time.deltaTime;
            CrewMember carrier = Member.CarriedBy;
            if (carrier != null) transform.position = new Vector3(carrier.Position.x, carrier.Position.y + 0.25f, carrier.Position.y * 0.01f - 0.02f);
            else transform.position = new Vector3(Member.Position.x, Member.Position.y - 0.2f, Member.Position.y * 0.01f);
            body.sortingOrder = carrier != null ? StationRenderer.OrderPawns + 2 : StationRenderer.OrderPawns;
            shadow.enabled = carrier == null;
            // aboard a shuttle flying in or out: drawn on its flying copy, over it (the copy flies above the map)
            Vector2 ridePos = Vector2.zero;
            float rideScale = 1f;
            bool riding = Member.InTransit && Sim != null && Sim.RideView(Member, out ridePos, out rideScale);
            if (riding)
            {
                transform.position = new Vector3(ridePos.x, ridePos.y - 0.2f * rideScale, 0f);
                transform.localScale = new Vector3(rideScale, rideScale, 1f);
            }
            else if (transform.localScale.x != 1f) transform.localScale = Vector3.one;
            if (riding && rideGroup == null) rideGroup = gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
            if (rideGroup != null)
            {
                rideGroup.enabled = riding;
                rideGroup.sortingOrder = ShuttleView.Lift + 8;   // on the flying copy, under the light and the fog
            }
            // inside a machine, or out of the player's sight (fog of war: behind walls and shut doors)
            bool hidden = Member.InMachine != null || (Member.InTransit && !riding) || (!riding && Member != Sim.Player && !FogOfWar.Visible(carrier != null ? carrier.Position : Member.Position));
            body.enabled = !hidden;
            if (hidden) { shadow.enabled = false; hands[0].enabled = false; hands[1].enabled = false; alert.enabled = false; cuffs.enabled = false; status.enabled = false; wanted.enabled = false; return; }
            alert.enabled = Member.BuckledTo >= 0 || carrier != null;
            if (alert.enabled) alert.color = carrier != null ? new Color(1f, 0.8f, 0.4f) : Color.white;
            bool down = Member.Lying && !Member.IsSilicon && Member.BodySprite == null;
            if (down && fall <= 0f) fallSide = Member.HitDir.x < -0.1f ? -1 : 1;   // fall away from the blow
            fall = Mathf.MoveTowards(fall, down ? 1f : 0f, dt / (down ? 0.32f : 0.22f));
            float eased = down ? 1f - (1f - fall) * (1f - fall) : fall * fall;
            body.sprite = frames[fall > 0.5f ? 0 : Mathf.Clamp(Member.Facing, 0, 3)];
            float bounce = down && fall >= 1f ? 0f : Mathf.Sin(fall * Mathf.PI) * 0.04f;
            body.transform.localRotation = Quaternion.Euler(0f, 0f, -90f * eased * fallSide + (eased < 0.01f ? Member.Tilt : 0f));   // + the WhiteMoon tilt while standing
            // BM body size: the person drawn larger or smaller, feet on the floor (the sprite's pivot is at the feet)
            float bs = Member.Profile != null ? Mathf.Clamp(Member.Profile.bodySize, 0.5f, 2f) : 1f;
            if (Member.BodySprite != null && Member.BodySprite.StartsWith("mech_")) bs = CharacterSprites.MechScale;   // an exosuit towers over people whatever the pilot's size
            // height stretches, build and weight widen (BM body_size + the creator's height / build / weight; a heavier
            // person is broader at the middle — approximated by width, there is no separate belly art)
            float sy = bs, sx = bs;
            if (Member.Profile != null && (Member.BodySprite == null || !Member.BodySprite.StartsWith("mech_")))
            {
                sy *= Mathf.Clamp(Member.Profile.height, 0.9f, 1.1f);
                sx *= Mathf.Clamp(Member.Profile.build, 0.9f, 1.12f) * (1f + Mathf.Clamp((Member.Profile.weight - 70) / 260f, -0.06f, 0.14f));
            }
            if (Mathf.Abs(body.transform.localScale.x - sx) > 0.001f || Mathf.Abs(body.transform.localScale.y - sy) > 0.001f) body.transform.localScale = new Vector3(sx, sy, 1f);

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

            offset += Member.PixelShift / 32f;   // WhiteMoon pixel shift
            if (Member.DodgeAnim > 0f) offset += Member.DodgeDir * 0.19f * Mathf.Sin(Mathf.Clamp01(1f - Member.DodgeAnim / 0.5f) * Mathf.PI);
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

            // Handcuffs on the wrists in front of the body; snapping shut (big, then tight, with a glint) when put on.
            bool cuffAnim = Member.CuffAnim > 0f;
            // on fire (BM OnFire.dmi "Standing"): the flames over the body in its facing, and the light they throw
            if (Member.OnFire)
            {
                if (flames == null)
                {
                    flames = StationRenderer.NewSprite(body.transform, "Flames", new Vector3(0f, 0f, -0.003f), StationRenderer.OrderPawns + 2);
                    flameGlow = StationRenderer.NewSprite(transform, "FlameGlow", new Vector3(0f, 0.3f, 0f), StationRenderer.OrderGlow);
                    Shader a = Resources.Load<Shader>("Shaders/Additive");
                    if (a != null) flameGlow.sharedMaterial = new Material(a);
                    flameGlow.sprite = SpriteLibrary.Get("glow");
                }
                flames.enabled = true;
                flames.sprite = SpriteLibrary.Frame("fx_onfire_" + Mathf.Clamp(Member.Facing, 0, 3), Time.time + Member.Id * 0.3f);
                flameGlow.enabled = true;
                float fl = 0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 7f, Member.Id);
                flameGlow.color = new Color(1f, 0.5f, 0.15f, 0.55f * fl);
                flameGlow.transform.localScale = Vector3.one * (2.6f + fl);
            }
            else if (flames != null) { flames.enabled = false; flameGlow.enabled = false; }
            // BM emissive layer: glowing eyes (their own pixels in their own colour) and, with "allow glow", the markings'
            // shapes and colours — drawn over the body on its frame, so it turns, leans and scales with it, brighter in the dark
            Sprite[] glowFrames = Member.Dead || Member.BodySprite != null || StationSim.Blind(Member) ? null : CharacterSprites.Glow(Member.Profile);
            if (glowFrames != null && eyeGlow == null)
            {
                eyeGlow = StationRenderer.NewSprite(body.transform, "Emissive", new Vector3(0f, 0f, -0.002f), StationRenderer.OrderGlow);
                Shader ea = Resources.Load<Shader>("Shaders/Additive");
                if (ea != null) eyeGlow.sharedMaterial = new Material(ea);
            }
            if (eyeGlow != null)
            {
                eyeGlow.enabled = glowFrames != null;
                if (glowFrames != null)
                {
                    eyeGlow.sprite = glowFrames[Mathf.Clamp(Member.Facing, 0, 3)];
                    float lit = StationRenderer.Current != null ? StationRenderer.Current.BrightnessAt(transform.position) : 1f;
                    float dk = Mathf.Clamp01(1f - lit * 1.3f);
                    eyeGlow.color = new Color(1f, 1f, 1f, 0.35f + 0.6f * dk);
                }
            }
            // (the old round eye blobs, UpdateEyeGlow, are replaced by the emissive layer above)
            UpdateFace();
            cuffs.enabled = (Member.Cuffed || cuffAnim) && Member.BodySprite == null && !Member.IsSilicon;   // ERP ties are drawn on the body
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
            // BM in-hand overlays (lefthand_file / righthand_file): drawn over the whole body, so the item sits in the hand
            // and turns with the person. Items BM has no in-hand sprite for are shown small at the hand.
            bool canHold = fall < 0.3f && Member.BodySprite == null;
            for (int hi = 0; hi < 2; hi++)
            {
                SpriteRenderer hr = hands[hi];
                ItemEntity it = Member.Hands[hi];
                hr.enabled = it != null && canHold;
                if (!hr.enabled) continue;
                int f = Mathf.Clamp(Member.Facing, 0, 3);
                Sprite[] strip = Inhands.Get(it.Def, hi == 0, it.On);
                bool active = hi == Member.ActiveHand;
                float rot = 0f;
                if (active && Member.AttackAnim > 0f && !Member.AttackRanged)
                {
                    // melee swing: the arm with the item sweeps through an arc around the shoulder
                    float k = Mathf.Clamp01(1f - Member.AttackAnim / 0.22f);
                    rot = Mathf.Sin(k * Mathf.PI) * (f == 3 ? 28f : -28f);
                }
                else if (active && it.Def.kind == "gun" && Member.AttackAnim > 0f)
                    rot = Mathf.Sin(Mathf.Clamp01(1f - Member.AttackAnim / 0.22f) * Mathf.PI) * (f == 3 ? -10f : 10f);   // recoil kick
                if (strip != null)
                {
                    hr.sprite = strip[f];
                    hr.flipX = false;
                    hr.transform.localScale = Vector3.one;
                    hr.transform.localPosition = new Vector3(0f, 0f, -0.001f);
                    // the far hand is behind the body: facing east the left hand, facing west the right hand
                    bool far = (f == 2 && hi == 0) || (f == 3 && hi == 1);
                    hr.sortingOrder = far ? StationRenderer.OrderPawns - 1 : StationRenderer.OrderPawns + 1;
                    hr.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
                }
                else
                {
                    hr.sprite = ContentDB.Instance.ItemSprite(it.Def);
                    // right hand is on the viewer's left when facing south (as BM draws it)
                    bool rightHand = hi == 1;
                    float step = Mathf.Sin(bob) * 0.015f;
                    Vector3 pos = f == 0 ? new Vector3(rightHand ? -0.19f : 0.19f, 0.06f + step, -0.001f)
                                : f == 1 ? new Vector3(rightHand ? 0.19f : -0.19f, 0.08f + step, 0.001f)
                                : new Vector3(f == 3 ? -0.1f : 0.1f, 0.06f + step, -0.001f);
                    hr.transform.localPosition = pos;
                    hr.transform.localScale = new Vector3(0.42f, 0.42f, 1f);
                    hr.flipX = f == 3;
                    bool far = f == 1 || (f == 2 && hi == 0) || (f == 3 && hi == 1);
                    hr.sortingOrder = far ? StationRenderer.OrderPawns - 1 : StationRenderer.OrderPawns + 1;
                    hr.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
                }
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
