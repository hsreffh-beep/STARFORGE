using System;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// A ghost (BM /mob/dead/observer): the dead person's own body, see-through and floating, with the wounds it died
    /// with (BM dam_mob.dmi overlays on every part, brute or burn by what killed it). The player's own ghost follows
    /// the observer camera; at the end of the shift every dead crew member's ghost rises over the body.
    /// </summary>
    public class GhostView : MonoBehaviour
    {
        public CrewMember Member;
        public Func<Vector2> At;
        public Func<int> Facing;
        public bool Wounds = true;   // an observer from the lobby is not dead: no wounds
        SpriteRenderer body;
        readonly SpriteRenderer[] wounds = new SpriteRenderer[6];
        Sprite[] frames;
        string appearance;
        float born;

        public static GhostView Make(CrewMember m, Func<Vector2> at, Func<int> facing)
        {
            GameObject go = new GameObject("Ghost_" + m.Name);
            GhostView g = go.AddComponent<GhostView>();
            g.Member = m; g.At = at; g.Facing = facing;
            g.body = StationRenderer.NewSprite(go.transform, "Body", Vector3.zero, StationRenderer.OrderMarkers - 2);
            for (int z = 0; z < 6; z++) g.wounds[z] = StationRenderer.NewSprite(g.body.transform, "Wound" + z, new Vector3(0f, 0f, -0.001f), StationRenderer.OrderMarkers - 1);
            g.born = Time.time;
            return g;
        }

        /// <summary>BM damage_overlays level for a part: brute "10/20/30" or burn "01/02/03"; a ghost always shows at
        /// least the second stage (it died of something).</summary>
        static string WoundState(CrewMember m, int z)
        {
            bool burn = m.Burn > m.Brute * 1.2f;
            float d = m.Limb[z] + (z <= 1 ? (burn ? m.Burn : m.Brute) * 0.3f : 0f);
            int lvl = d >= 45f ? 3 : 2;
            return "fx_dam_" + StationSim.Zones[z] + "_" + (burn ? "0" + lvl : lvl + "0");
        }

        void LateUpdate()
        {
            HangWatch.Stage = "GhostView.LateUpdate";
            if (Member == null || At == null) return;
            string key = (Member.BodySprite ?? "") + Member.Profile.AppearanceKey + Member.WornHash;
            if (key != appearance)
            {
                frames = Member.BodySprite != null ? CharacterSprites.Body(Member.BodySprite) : null;
                if (frames == null) frames = CharacterSprites.ForCrew(Member);
                appearance = key;
            }
            float t = Time.time;
            Vector2 p = At();
            float rise = Mathf.Clamp01((t - born) / 1.2f);   // rises out of the body
            transform.position = new Vector3(p.x, p.y - 0.2f + 0.14f * rise + Mathf.Sin(t * 1.6f + Member.Id) * 0.06f, p.y * 0.01f - 0.05f);
            int f = Mathf.Clamp(Facing != null ? Facing() : 0, 0, 3);
            body.sprite = frames[f];
            float a = (0.42f + 0.08f * Mathf.Sin(t * 2.3f + Member.Id)) * rise;
            body.color = new Color(0.72f, 0.82f, 1f, a);
            bool human = Member.BodySprite == null && !Member.IsSilicon;
            for (int z = 0; z < 6; z++)
            {
                SpriteRenderer w = wounds[z];
                w.enabled = Wounds && human && !Member.LimbMissing[z];
                if (!w.enabled) continue;
                Sprite[] strip = SpriteLibrary.Frames(WoundState(Member, z));
                w.sprite = strip[Mathf.Min(f, strip.Length - 1)];
                w.color = new Color(1f, 0.7f, 0.72f, a * 1.25f);
            }
        }
    }
}
