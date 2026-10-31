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
                if (c.Kind == "slime")
                {
                    string key = "slime_" + c.Colour.Replace(" ", "_");
                    bool eating = c.PreyAnimal != null || c.PreyCrew != null;
                    v.sprite = c.Dead ? SpriteLibrary.Get(key + "_dead") : SpriteLibrary.Frame(key + (eating ? "_eat" : c.Adult ? "_adult" : "_baby"), t + c.Id * 0.37f);
                    v.color = new Color(1f, 1f, 1f, c.Dead ? 0.8f : 0.92f);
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
    }
}
