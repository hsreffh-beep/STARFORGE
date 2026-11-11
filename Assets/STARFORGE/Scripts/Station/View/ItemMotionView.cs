using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Floor items in motion, drawn on their own instead of in the baked item chunks: a thrown item flies along an arc,
    /// spinning, with its shadow on the floor, and lands with a little squash; a dropped one falls out of the hand; a pulled
    /// one slides smoothly. The simulation still moves items in one step (throws resolve at once, as in BM), so this only
    /// animates what changed between two looks at a chunk. It works the same on a network client, which only sees positions.
    /// </summary>
    public class ItemMotionView
    {
        class Motion
        {
            public ItemEntity Item;
            public Vector2 From, To;
            public float T, Dur, Arc, Turns, Lift;
            public bool Thrown;
            public bool Pickup;     // a ghost of the item flying from the floor into the hand that took it
            public GameObject Go;
            public Transform Body, Shadow;
            public MeshFilter BodyMesh, ShadowMesh;
            public MeshRenderer BodyR, ShadowR;
            public StationSprite Sprite;
        }

        struct Seen { public Vector2 Pos; public float Time; }

        readonly StationSim sim;
        readonly Transform root;
        readonly Material[] materials;
        readonly System.Action<Int2> landed;
        readonly Dictionary<int, Seen> onFloor = new Dictionary<int, Seen>();
        readonly Dictionary<int, Seen> inHand = new Dictionary<int, Seen>();
        readonly Dictionary<int, Motion> active = new Dictionary<int, Motion>();
        readonly List<Motion> pool = new List<Motion>();
        readonly List<int> done = new List<int>();
        static readonly Color ShadowTint = new Color(0f, 0f, 0.02f, 0.32f);
        float clock;

        public ItemMotionView(StationSim sim, Transform parent, Material[] materials, System.Action<Int2> landed)
        {
            this.sim = sim;
            this.materials = materials;
            this.landed = landed;
            root = new GameObject("ItemMotion").transform;
            root.SetParent(parent, false);
        }

        /// <summary>
        /// Called by the chunk builder for every floor item: true while the item is (or just started) moving, so the chunk
        /// leaves it out and this view draws it.
        /// </summary>
        public bool Track(ItemEntity e)
        {
            Seen was, hand;
            bool knewFloor = onFloor.TryGetValue(e.Id, out was);
            bool knewHand = inHand.TryGetValue(e.Id, out hand) && clock - hand.Time < 1.5f && (!knewFloor || hand.Time > was.Time);
            onFloor[e.Id] = new Seen { Pos = e.Pos, Time = clock };
            Motion m;
            if (active.TryGetValue(e.Id, out m))
            {
                if ((m.To - e.Pos).sqrMagnitude > 0.0001f) Retarget(m, e.Pos);
                return true;
            }
            Vector2 from;
            bool fromHand = false;
            if (knewHand) { from = hand.Pos; fromHand = true; }
            else if (knewFloor) from = was.Pos;
            else return false;   // first look (station load): nothing to animate
            float d = (e.Pos - from).magnitude;
            if (!fromHand && d < 0.03f) return false;
            if (fromHand) inHand.Remove(e.Id);
            Start(e, from, fromHand);
            return true;
        }

        void Start(ItemEntity e, Vector2 from, bool fromHand)
        {
            StationSprite r = ContentDB.Instance.ItemRect(e);
            if (r == null || ContentDB.Instance.ItemSheet(r.sheet) == null) return;
            Motion m = pool.Count > 0 ? pool[pool.Count - 1] : NewMotion();
            if (pool.Count > 0) pool.RemoveAt(pool.Count - 1);
            m.Item = e;
            m.From = from;
            m.To = e.Pos;
            m.T = 0f;
            float d = (e.Pos - from).magnitude;
            m.Thrown = fromHand && d > 1.3f;
            m.Pickup = false;
            if (m.Thrown)
            {
                // BM throw: the item crosses the room in a fraction of a second; heavier things spin less
                m.Dur = 0.08f + d * 0.055f;
                m.Arc = Mathf.Min(0.75f, 0.2f + d * 0.07f);
                m.Turns = Mathf.Max(1f, Mathf.Round(d * (e.Def.wclass >= 4 ? 0.15f : 0.35f))) * (e.Pos.x >= from.x ? -1f : 1f);
                m.Lift = 0.35f;
            }
            else if (fromHand)
            {
                m.Dur = 0.18f;   // a drop: out of the hand to the floor, with one small bounce
                m.Arc = 0f;
                m.Turns = 0f;
                m.Lift = 0.3f;
            }
            else
            {
                m.Dur = Mathf.Clamp(d * 0.12f, 0.06f, 0.22f);   // pulled, pushed, slid: smooth glide between steps
                m.Arc = 0f;
                m.Turns = 0f;
                m.Lift = 0f;
            }
            SetSprite(m, r);
            m.Go.SetActive(true);
            active[e.Id] = m;
            Place(m, 0f);
        }

        /// <summary>Picked up: the item hops from where it lay into the hand, shrinking a little (it is drawn in the hand next).</summary>
        void StartPickup(ItemEntity e, Vector2 from, Vector2 to)
        {
            StationSprite r = ContentDB.Instance.ItemRect(e);
            if (r == null || ContentDB.Instance.ItemSheet(r.sheet) == null) return;
            Motion m = pool.Count > 0 ? pool[pool.Count - 1] : NewMotion();
            if (pool.Count > 0) pool.RemoveAt(pool.Count - 1);
            m.Item = e; m.From = from; m.To = to; m.T = 0f; m.Dur = 0.13f;
            m.Thrown = false; m.Pickup = true; m.Arc = 0.12f; m.Turns = 0f; m.Lift = 0f;
            SetSprite(m, r);
            m.Go.SetActive(true);
            active[e.Id] = m;
            Place(m, 0f);
        }

        void Retarget(Motion m, Vector2 to)
        {
            // a pulled item moves again before the glide ends: continue from where it is drawn now
            Vector2 shown = Ground(m, Progress(m));
            m.From = shown;
            m.To = to;
            m.T = 0f;
            m.Thrown = false;
            m.Pickup = false;
            m.Arc = 0f; m.Turns = 0f; m.Lift = 0f;
            m.Dur = Mathf.Clamp((to - shown).magnitude * 0.12f, 0.06f, 0.22f);
        }

        Motion NewMotion()
        {
            Motion m = new Motion();
            m.Go = new GameObject("MovingItem");
            m.Go.transform.SetParent(root, false);
            m.Shadow = new GameObject("Shadow").transform;
            m.Shadow.SetParent(m.Go.transform, false);
            m.ShadowMesh = m.Shadow.gameObject.AddComponent<MeshFilter>();
            m.ShadowR = m.Shadow.gameObject.AddComponent<MeshRenderer>();
            m.Body = new GameObject("Body").transform;
            m.Body.SetParent(m.Go.transform, false);
            m.BodyMesh = m.Body.gameObject.AddComponent<MeshFilter>();
            m.BodyR = m.Body.gameObject.AddComponent<MeshRenderer>();
            foreach (MeshRenderer mr in new[] { m.ShadowR, m.BodyR })
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            m.BodyMesh.sharedMesh = new Mesh();
            m.ShadowMesh.sharedMesh = new Mesh();
            return m;
        }

        void SetSprite(Motion m, StationSprite r)
        {
            m.Sprite = r;
            Texture2D sheet = ContentDB.Instance.ItemSheet(r.sheet);
            Material mat = materials[Mathf.Min(r.sheet, materials.Length - 1)];
            m.BodyR.sharedMaterial = mat;
            m.ShadowR.sharedMaterial = mat;
            FillQuad(m.BodyMesh.sharedMesh, r, sheet, Color.white);
            FillQuad(m.ShadowMesh.sharedMesh, r, sheet, ShadowTint);
        }

        /// <summary>A quad centred on the pivot, so the item can spin around its middle.</summary>
        static void FillQuad(Mesh mesh, StationSprite r, Texture2D sheet, Color c)
        {
            float hw = r.w / 64f, hh = r.h / 64f;
            float u0 = r.x / (float)sheet.width, v0 = r.y / (float)sheet.height;
            float u1 = (r.x + r.w) / (float)sheet.width, v1 = (r.y + r.h) / (float)sheet.height;
            mesh.Clear();
            mesh.vertices = new[] { new Vector3(-hw, -hh), new Vector3(-hw, hh), new Vector3(hw, hh), new Vector3(hw, -hh) };
            mesh.uv = new[] { new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0) };
            mesh.colors = new[] { c, c, c, c };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
        }

        static float Progress(Motion m) { return m.Dur <= 0f ? 1f : Mathf.Clamp01(m.T / m.Dur); }

        static Vector2 Ground(Motion m, float k)
        {
            // throws decelerate a little toward the end; glides ease in and out
            float e = m.Thrown ? k * (1.35f - 0.35f * k) : k * k * (3f - 2f * k);
            return Vector2.Lerp(m.From, m.To, e);
        }

        void Place(Motion m, float k)
        {
            Vector2 g = Ground(m, k);
            float h = 0f;
            if (m.Thrown || m.Pickup) h = 4f * m.Arc * k * (1f - k) + m.Lift * (1f - k);
            else if (m.Lift > 0f)
            {
                // a drop: falls from hand height, then one bounce of a fifth of it
                h = k < 0.7f ? m.Lift * (1f - (k / 0.7f) * (k / 0.7f)) : m.Lift * 0.2f * 4f * ((k - 0.7f) / 0.3f) * (1f - (k - 0.7f) / 0.3f);
            }
            float squash = 1f;
            if (m.Thrown && k > 0.92f) squash = 1f - (1f - (k - 0.92f) / 0.08f) * 0.12f;
            m.Go.transform.position = new Vector3(g.x, g.y, 0f);
            m.Body.localPosition = new Vector3(0f, h, 0f);
            m.Body.localRotation = Quaternion.Euler(0f, 0f, m.Turns * 360f * (m.Thrown ? 1f - (1f - k) * (1f - k) : 0f));
            m.Body.localScale = m.Pickup ? Vector3.one * (1f - 0.45f * k) : new Vector3(2f - squash, squash, 1f);
            float s = Mathf.Clamp(1f - h * 0.6f, 0.55f, 1f);
            m.Shadow.localPosition = new Vector3(1.5f / 32f, -2f / 32f, 0f);
            m.Shadow.localScale = new Vector3(s, s * 0.7f, 1f);
            m.ShadowR.sortingOrder = StationRenderer.OrderItems;
            m.BodyR.sortingOrder = h > 0.05f ? StationRenderer.OrderPawns + 2 : StationRenderer.OrderItems + 1;
        }

        /// <summary>Every frame: remember what each hand holds (a drop or throw starts there), advance the motions.</summary>
        public void Update(float dt)
        {
            clock += dt;
            foreach (CrewMember c in sim.Crew)
                for (int h = 0; h < c.Hands.Length; h++)
                {
                    ItemEntity e = c.Hands[h];
                    if (e == null) continue;
                    Vector2 hand = c.Position + new Vector2(0f, 0.15f);
                    Seen was, floor;
                    bool held = inHand.TryGetValue(e.Id, out was) && clock - was.Time < dt * 3f + 0.05f;
                    if (!held && onFloor.TryGetValue(e.Id, out floor) && (!inHand.ContainsKey(e.Id) || floor.Time > was.Time)
                        && (floor.Pos - hand).magnitude < 2.5f && !active.ContainsKey(e.Id))
                        StartPickup(e, floor.Pos, hand);
                    onFloor.Remove(e.Id);
                    inHand[e.Id] = new Seen { Pos = hand, Time = clock };
                }
            if (inHand.Count > 512)
            {
                done.Clear();
                foreach (KeyValuePair<int, Seen> kv in inHand) if (clock - kv.Value.Time > 2f) done.Add(kv.Key);
                foreach (int id in done) inHand.Remove(id);
            }
            if (active.Count == 0) return;
            done.Clear();
            foreach (KeyValuePair<int, Motion> kv in active)
            {
                Motion m = kv.Value;
                ItemEntity e = m.Item;
                bool gone = !m.Pickup && (e.Holder != null || e.Container != null || e.InItem != null || !OnFloor(e));
                m.T += dt;
                if (gone || m.T >= m.Dur) { done.Add(kv.Key); continue; }
                Place(m, Progress(m));
            }
            foreach (int id in done)
            {
                Motion m = active[id];
                active.Remove(id);
                m.Go.SetActive(false);
                m.Item = null;
                pool.Add(m);
                if (landed != null && !m.Pickup) landed(new Int2(Mathf.FloorToInt(m.To.x), Mathf.FloorToInt(m.To.y)));   // bake it back into its chunk
            }
        }

        bool OnFloor(ItemEntity e)
        {
            List<ItemEntity> l = sim.ItemsAt(new Int2(Mathf.FloorToInt(e.Pos.x), Mathf.FloorToInt(e.Pos.y)));
            return l != null && l.Contains(e);
        }

        public void Clear()
        {
            if (root != null) Object.Destroy(root.gameObject);
            active.Clear();
            pool.Clear();
        }
    }
}
