using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// After death (BM ghost / observer): the player leaves the body as a see-through ghost no one alive can see. It
    /// flies through walls (WASD, Shift faster), sees the whole station, follows a person around by clicking them (BM
    /// orbit), jumps to any area (BM teleport) or back to its own body, and goes back into the body if it is brought
    /// back to life (BM reenter corpse). At the end of the shift the ghosts of all the dead rise over their bodies.
    /// </summary>
    public partial class StationGame
    {
        public bool Observer;
        /// <summary>The main menu's "Наблюдатель": the shift starts with the player a ghost, no body on the station (BM
        /// observe from the lobby); a ghost role can still be taken.</summary>
        public bool StartAsObserver, ObserverOnly;
        GhostView playerGhost;
        int ghostFacing;
        readonly Dictionary<CrewMember, GhostView> shiftEndGhosts = new Dictionary<CrewMember, GhostView>();

        public CrewMember ObserverFollowing { get { return Observer ? ghostWatch : null; } }

        public void BecomeObserver()
        {
            if (Sim == null || Sim.Player == null || !Sim.Player.Dead || Observer) return;
            Observer = true;
            AGhost = false;
            ghostWatch = null;
            ghostPos = Sim.Player.Position;
            ghostFacing = Mathf.Clamp(Sim.Player.Facing, 0, 3);
            if (playerGhost == null) playerGhost = GhostView.Make(Sim.Player, () => ghostPos, () => ghostFacing);
            playerGhost.gameObject.SetActive(true);
            Sound.Click();
        }

        /// <summary>A shift watched from the start: the body the sim needs waits asleep at CentCom, out of everyone's way.</summary>
        void ObserveFromStart()
        {
            StartAsObserver = false;
            ObserverOnly = true;
            CrewMember body = Sim.Player;
            StationNamedPoint cc = System.Array.Find(Sim.Map.File.levelPoints ?? new StationNamedPoint[0], p => p.name == "centcom");
            if (cc != null) body.Position = new Vector2(cc.x + 0.5f, cc.y + 0.5f);
            body.Path.Clear();
            Observer = true;
            AGhost = false;
            ghostWatch = null;
            CrewMember first = Sim.Crew.Find(c => c != body);
            ghostPos = first != null ? first.Position : body.Position;
            if (playerGhost == null) playerGhost = GhostView.Make(body, () => ghostPos, () => ghostFacing);
            playerGhost.Wounds = false;
            CameraRig.SnapTo(ghostPos);
        }

        /// <summary>Back into the body: only once it lives again (defibrillated, cloned, healed).</summary>
        public string ReenterCorpse()
        {
            if (!Observer) return null;
            if (ObserverOnly) return "У наблюдателя нет тела. Можно занять роль призрака.";
            if (Sim.Player.Dead) return "Тело мертво. Вернуться можно, когда его оживят.";
            Observer = false;
            ghostWatch = null;
            if (playerGhost != null) playerGhost.gameObject.SetActive(false);
            return null;
        }

        public void ObserverJump(Vector2 to) { ghostWatch = null; ghostPos = to; }

        public void ObserverFollow(CrewMember c) { if (c == null) return; ghostWatch = c; ghostPos = c.Position; }

        /// <summary>The observer's own flight (called with the movement keys' direction).</summary>
        void SteerObserver(Vector2 g)
        {
            if (g != Vector2.zero) ghostFacing = Mathf.Abs(g.x) > Mathf.Abs(g.y) ? (g.x > 0f ? 2 : 3) : (g.y > 0f ? 1 : 0);
            if (ghostWatch != null)
            {
                // BM orbit: circling the person followed
                float t = Time.unscaledTime * 1.8f;
                ghostPos = ghostWatch.Position + new Vector2(Mathf.Cos(t), Mathf.Sin(t) * 0.6f) * 0.8f;
                ghostFacing = Mathf.Sin(t) > 0f ? 3 : 2;
            }
        }

        /// <summary>BM ghost role spawners: wake up in a free sleeper as someone new; the old body stays where it lies.</summary>
        public void TakeGhostRole(GhostRole r)
        {
            if (!Observer || Sim == null) return;
            string why;
            CrewMember c = Sim.TakeGhostRole(r, Sim.Player?.Profile, out why);
            if (c == null) { UI.Toast(why); return; }
            Sim.Possess(c);
            Observer = false;
            ObserverOnly = false;
            ghostWatch = null;
            if (playerGhost != null) Destroy(playerGhost.gameObject);
            playerGhost = null;
            CameraRig.SnapTo(c.Position);
            UI.ShowRoleIntro(r.Name, c.GhostRoleText);
            if (r.Hermit) UI.PlayCryoWake();   // the hermit thaws out of the shelter's cryopod
            Sound.Click();
        }

        void HandleObserverMouse()
        {
            if (!GIn.GetMouseButtonDown(0)) return;
            CrewMember who = CrewUnderMouse();
            if (who != null && who != Sim.Player) { ObserverFollow(who); UI.Toast("Вы следуете за: " + who.Name + ". WASD — отпустить."); }
        }

        /// <summary>The ghosts' looks each frame: the player's own, and at the end of the shift everyone else's.</summary>
        void TickGhosts()
        {
            if (playerGhost != null) playerGhost.gameObject.SetActive(Observer);
            if (Sim == null || !Sim.ShiftOver) return;
            foreach (CrewMember c in Sim.Crew)
            {
                if (!c.Dead || c == Sim.Player || shiftEndGhosts.ContainsKey(c)) continue;
                CrewMember dead = c;
                float seed = c.Id * 1.37f;
                // hovering over the body, drifting slowly around it
                shiftEndGhosts[c] = GhostView.Make(c,
                    () => dead.Position + new Vector2(Mathf.Sin(Time.time * 0.4f + seed) * 0.7f, 0.3f + Mathf.Sin(Time.time * 0.31f + seed * 2f) * 0.35f),
                    () => Mathf.Cos(Time.time * 0.4f + seed) > 0f ? 2 : 3);
            }
        }

        void ClearGhosts()
        {
            Observer = false;
            ObserverOnly = false;
            ghostWatch = null;
            if (playerGhost != null) Destroy(playerGhost.gameObject);
            playerGhost = null;
            foreach (GhostView g in shiftEndGhosts.Values) if (g != null) Destroy(g.gameObject);
            shiftEndGhosts.Clear();
        }
    }
}
