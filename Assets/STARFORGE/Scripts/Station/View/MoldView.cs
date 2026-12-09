using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The mold (StationSim.Mold): its pulsing resin over the floor and its core, bulbs and hatcheries
    /// (WhiteMoon blob_resin / blob_core / blob_bulb / blob_spawner), tinted the mold's colour.</summary>
    public class MoldView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();

        public MoldView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Mold").transform;
            root.SetParent(parent, false);
        }

        SpriteRenderer Get(int n, int order)
        {
            while (pool.Count <= n) pool.Add(StationRenderer.NewSprite(root, "Mold", Vector3.zero, order));
            SpriteRenderer r = pool[n];
            r.sortingOrder = order;
            r.enabled = true;
            r.transform.rotation = Quaternion.identity;   // pooled: a sorter mark may have turned it
            return r;
        }

        public void Update()
        {
            int n = 0;
            if (sim.MoldResin.Count > 0 || sim.MoldParts.Count > 0)
            {
                Camera cam = Camera.main;
                Rect view = cam != null ? new Rect(cam.transform.position.x - cam.orthographicSize * cam.aspect - 1f, cam.transform.position.y - cam.orthographicSize - 1f, cam.orthographicSize * cam.aspect * 2f + 2f, cam.orthographicSize * 2f + 2f) : new Rect(-1e5f, -1e5f, 2e5f, 2e5f);
                float t = Time.time;
                Color tint = sim.MoldColor;
                foreach (int i in sim.MoldResin)
                {
                    Int2 c = sim.Map.FromIndex(i);
                    if (!view.Contains(new Vector2(c.x, c.y))) continue;
                    SpriteRenderer r = Get(n++, StationRenderer.OrderDecals + 1);
                    r.sprite = SpriteLibrary.Frame("mold_blob_floor", t + (c.x * 7 + c.y * 3) * 0.13f);
                    r.color = new Color(tint.r, tint.g, tint.b, 0.85f);
                    r.transform.position = new Vector3(c.x + 0.5f, c.y + 0.5f, -0.01f);
                }
                foreach (MoldPart p in sim.MoldParts)
                {
                    SpriteRenderer r = Get(n++, StationRenderer.OrderObjects);
                    string s = p.Kind == "core" ? "mold_blob_core" : p.Kind == "hatchery" ? "mold_blob_spawner" : p.Full ? "mold_blob_bulb_full" : "mold_blob_bulb_empty";
                    r.sprite = SpriteLibrary.Frame(s, t);
                    float hurt = p.MaxHp > 0f ? Mathf.Clamp01(p.Hp / p.MaxHp) : 1f;
                    r.color = Color.Lerp(new Color(1f, 0.4f, 0.4f), tint, 0.4f + 0.6f * hurt);
                    r.transform.position = new Vector3(p.Cell.x + 0.5f, p.Cell.y + 0.5f, -0.02f);
                }
            }
            // SierraBay12 Zone anomalies: a faint shimmer, plain under a detector, the effect when one goes off
            foreach (ZoneTrap z in sim.ZoneTraps)
            {
                bool active = sim.Elapsed < z.ActiveUntil;
                bool shown = sim.DetectorShows(z);
                float shimmer = 0.10f + 0.08f * Mathf.Sin(Time.time * 2.3f + z.Cell.x * 1.7f + z.Cell.y);
                SpriteRenderer r = Get(n++, StationRenderer.OrderObjects);
                string idle = z.Kind == "teleport" ? "zone_teleport" : "zone_" + z.Kind + "_idle";
                r.sprite = active ? SpriteLibrary.Frame(z.Kind == "electra" ? "zone_electra_activation" : z.Kind == "zharka" ? "zone_zharka_active" : idle, sim.Elapsed - (z.ActiveUntil - 1.2f)) : SpriteLibrary.Frame(idle, Time.time);
                r.color = new Color(1f, 1f, 1f, active ? 1f : shown ? 0.85f : shimmer);
                r.transform.position = new Vector3(z.Cell.x + 0.5f, z.Cell.y + 0.5f, -0.02f);
            }
            // WhiteMoon gunpoint: the crosshair over whoever is held up (locking, then locked)
            foreach (GunpointState gp in sim.Gunpoints)
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderAboveMob);
                r.sprite = SpriteLibrary.Frame(gp.Locked ? "wm_gp_locked" : "wm_gp_locking", Time.time);
                r.color = Color.white;
                r.transform.position = new Vector3(gp.Target.Position.x, gp.Target.Position.y + 0.15f, -0.02f);
                r.transform.rotation = Quaternion.identity;
            }
            // WhiteMoon ammunitions workbenches (no map sprite): idle, loaded, working
            foreach (Machine ab in sim.MachinesOf("ammo_workbench"))
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderObjects);
                r.sprite = ab.Active > 0f ? SpriteLibrary.Frame("wm_ammobench_process", Time.time) : SpriteLibrary.Get(ab.Contents.Count > 0 ? "wm_ammobench_loaded" : "wm_ammobench");
                r.color = Color.white;
                r.transform.position = new Vector3(ab.X + 0.5f, ab.Y + 0.5f, -0.01f);
            }
            // WhiteMoon quick-deploy barricades, turned the way they were set
            foreach (int qk in sim.DeployedCades)
            {
                if (sim.Map.Removed[qk]) continue;
                StationObject qo = sim.Map.File.objects[qk];
                Sprite[] fr = SpriteLibrary.Frames(qo.type == StationSim.CadePlasteel ? "wm_cade_plasteel_0" : "wm_cade_metal_0");
                SpriteRenderer r = Get(n++, StationRenderer.OrderObjects + 1);
                r.sprite = fr[Mathf.Clamp(qo.dir, 0, fr.Length - 1)];
                r.color = Color.white;
                r.transform.position = new Vector3(qo.x + 0.5f, qo.y + 0.5f, -0.01f);
            }
            // WhiteMoon cargo marks
            foreach (CargoMark mk in sim.CargoMarks)
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderDecals + 1);
                r.sprite = SpriteLibrary.Get("wm_marker");
                r.color = new Color(1f, 1f, 1f, 0.85f + 0.15f * Mathf.Sin(Time.time * 3f));
                r.transform.position = new Vector3(mk.Cell.x + 0.5f, mk.Cell.y + 0.5f, -0.01f);
            }
            // WhiteMoon conveyor sorter marks, turned the way they shove
            foreach (ConveyorSorter cs in sim.Sorters)
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderDecals + 1);
                r.sprite = SpriteLibrary.Frame("wm_sorter", Time.time);
                r.color = Color.white;
                r.transform.position = new Vector3(cs.Cell.x + 0.5f, cs.Cell.y + 0.5f, -0.01f);
                r.transform.rotation = Quaternion.Euler(0f, 0f, cs.Dir == 1 ? 0f : cs.Dir == 0 ? 180f : cs.Dir == 2 ? -90f : 90f);
            }
            // SierraBay12 chemical mines: flat, with a faint blinking light
            foreach (ChemMine cmn in sim.ChemMines)
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderDecals + 1);
                r.sprite = SpriteLibrary.Frame("sierra_mine_act", Time.time);
                r.color = new Color(1f, 1f, 1f, cmn.Planter == sim.Player ? 0.9f : 0.35f);
                r.transform.position = new Vector3(cmn.Cell.x + 0.5f, cmn.Cell.y + 0.5f, -0.01f);
            }
            // BM decal painter's decals (StationSim.AirlockPainter)
            foreach (StationSim.PaintedDecal pd in sim.PaintedDecals)
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderDecals);
                Sprite[] fr = SpriteLibrary.Frames(pd.Sprite);
                r.sprite = fr[Mathf.Clamp(pd.Dir, 0, fr.Length - 1)];
                r.color = Color.white;
                r.transform.position = new Vector3(pd.Cell.x + 0.5f, pd.Cell.y + 0.5f, -0.005f);
            }
            // WhiteMoon smithy (StationSim.Forging)
            foreach (ForgeStation f in sim.Smithy)
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderObjects);
                r.sprite = f.Kind == "wheel" ? SpriteLibrary.Get("prim_throw_wheel_empty") : f.Kind == "sauna" ? (f.Lit ? SpriteLibrary.Frame("celadon_sauna_oven_on", Time.time) : SpriteLibrary.Get("celadon_sauna_oven")) : f.Kind == "forge" ? (f.Temp >= 50f ? SpriteLibrary.Frame("forge_forge_active", Time.time) : SpriteLibrary.Get("forge_forge_inactive")) : SpriteLibrary.Get(f.Kind == "anvil" ? "forge_anvil_empty" : "forge_water_basin");
                r.color = Color.white;
                r.transform.position = new Vector3(f.Cell.x + 0.5f, f.Cell.y + 0.5f, -0.02f);
                if (f.Kind == "anvil" && f.OnAnvil != null)
                {
                    SpriteRenderer b = Get(n++, StationRenderer.OrderObjects + 1);
                    b.sprite = SpriteLibrary.Get("forge_hot_plate");
                    b.color = Color.white;
                    b.transform.position = new Vector3(f.Cell.x + 0.5f, f.Cell.y + 0.6f, -0.03f);
                }
            }
            // WhiteMoon ore veins on the planet (StationSim.OreVeins)
            foreach (OreVeinNode v in sim.OreVeins)
            {
                SpriteRenderer r = Get(n++, StationRenderer.OrderObjects);
                r.sprite = SpriteLibrary.Get("vein_" + v.Kind + v.Variant + (v.Depleted ? "_depleted" : ""));
                r.color = Color.white;
                r.transform.position = new Vector3(v.Cell.x + 0.5f, v.Cell.y + 0.5f, -0.02f);
            }
            for (int k = n; k < pool.Count; k++) pool[k].enabled = false;
        }

        public void Clear() { if (root != null) Object.Destroy(root.gameObject); }
    }
}
