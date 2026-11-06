using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Pixel-exact picking: a thing is under the cursor only where its sprite has an opaque pixel (not its tile, not
    /// its bounding box), like BYOND's mouse opacity. Works without a camera, so the self-test checks it.
    /// </summary>
    public static class Picking
    {
        const float AlphaCut = 0.15f;

        static bool Opaque(Texture2D tex, int x, int y)
        {
            if (tex == null) return true;
            try { return tex.GetPixel(x, y).a > AlphaCut; }
            catch (UnityException) { return true; }   // texture not readable: fall back to the rectangle
        }

        /// <summary>A floor item is drawn centred on its position at 32 px per tile.</summary>
        public static bool ItemOpaque(ItemEntity e, Vector2 w)
        {
            StationSprite r = ContentDB.Instance.ItemRect(e.Def);
            if (r == null) return (w - e.Pos).magnitude < 0.25f;
            float x0 = e.Pos.x - r.w / 64f, y0 = e.Pos.y - r.h / 64f;
            int ix = Mathf.FloorToInt((w.x - x0) * 32f), iy = Mathf.FloorToInt((w.y - y0) * 32f);
            if (ix < 0 || iy < 0 || ix >= r.w || iy >= r.h) return false;
            return Opaque(ContentDB.Instance.ItemSheet(r.sheet), r.x + ix, r.y + iy);
        }

        /// <summary>A map object is drawn from its tile corner plus its pixel offset.</summary>
        public static bool ObjectOpaque(StationAtlas atlas, StationObject o, Vector2 w)
        {
            if (atlas == null || !atlas.Valid(o.s)) return false;
            StationSprite r = atlas.Rect(o.s);
            float x0 = o.x + o.px / 32f, y0 = o.y + o.py / 32f;
            int ix = Mathf.FloorToInt((w.x - x0) * 32f), iy = Mathf.FloorToInt((w.y - y0) * 32f);
            if (ix < 0 || iy < 0 || ix >= r.w || iy >= r.h) return false;
            return Opaque(atlas.Sheet(r.sheet), r.x + ix, r.y + iy);
        }

        /// <summary>
        /// The person whose sprite covers the point. Standing: the composed body frame (pivot 0.5/0.3, drawn 0.2 lower);
        /// lying (the sprite is turned): a box around the body.
        /// </summary>
        public static CrewMember CrewAt(StationSim sim, Vector2 w)
        {
            CrewMember best = null;
            float bestY = float.MaxValue;
            foreach (CrewMember c in sim.Crew)
            {
                Vector2 d = w - c.Position;
                if (Mathf.Abs(d.x) > 0.6f || d.y < -0.7f || d.y > 0.9f) continue;
                bool hit;
                if (c.Lying && !c.IsSilicon) hit = Mathf.Abs(d.x) < 0.55f && d.y > -0.45f && d.y < 0.05f;
                else
                {
                    Sprite[] frames = c.BodySprite != null ? CharacterSprites.Body(c.BodySprite) : CharacterSprites.ForCrew(c);
                    Sprite s = frames != null ? frames[Mathf.Clamp(c.Facing, 0, 3)] : null;
                    if (s == null) hit = d.magnitude < 0.45f;
                    else
                    {
                        // sprite origin: pivot (0.5, 0.3) of a 32 px frame placed at (x, y - 0.2)
                        float x0 = c.Position.x - 0.5f, y0 = c.Position.y - 0.2f - 0.3f;
                        // the frame may be detailed (upscaled k times): read its pixels at its own resolution
                        float k = s.rect.width / 32f;
                        int size = Mathf.RoundToInt(s.rect.width);
                        int ix = Mathf.FloorToInt((w.x - x0) * 32f * k), iy = Mathf.FloorToInt((w.y - y0) * 32f * k);
                        hit = ix >= 0 && iy >= 0 && ix < size && iy < size && Opaque(s.texture, (int)s.rect.x + ix, (int)s.rect.y + iy);
                    }
                }
                // Overlapping people: the one in front (lower on the screen) wins, like the draw order.
                if (hit && c.Position.y < bestY) { bestY = c.Position.y; best = c; }
            }
            return best;
        }
    }
}
