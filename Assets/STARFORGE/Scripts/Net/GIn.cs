using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>One frame of a player's input, sent by a network client and replayed on the host (keys by code and by
    /// keybind action, mouse buttons, the cursor in world and screen space).</summary>
    public class VirtualInput
    {
        public readonly HashSet<int> Held = new HashSet<int>(), Down = new HashSet<int>(), Up = new HashSet<int>();
        public readonly HashSet<string> Actions = new HashSet<string>(), HeldActions = new HashSet<string>();
        public bool[] Mouse = new bool[3], MouseDown = new bool[3];
        public Vector2 World;            // the cursor in world space (the client's camera)
        public Vector2 Screen;           // the cursor in screen pixels
        public bool OverUI;
        public Vector2 Move;
        public int Mods;
        public bool AnyDown { get { return Down.Count > 0; } }

        public void ClearEdges()
        {
            Down.Clear(); Up.Clear(); Actions.Clear();
            for (int i = 0; i < 3; i++) MouseDown[i] = false;
        }
    }

    /// <summary>
    /// The input the game code reads: Unity's Input for the local player, or a network client's replayed frame while the
    /// host runs that player's actions (StationGame.Net).
    /// </summary>
    public static class GIn
    {
        public static VirtualInput V;

        public static bool GetKey(KeyCode k) { return V != null ? V.Held.Contains((int)k) : Input.GetKey(k); }
        public static bool GetKeyDown(KeyCode k) { return V != null ? V.Down.Contains((int)k) : Input.GetKeyDown(k); }
        public static bool GetKeyUp(KeyCode k) { return V != null ? V.Up.Contains((int)k) : Input.GetKeyUp(k); }
        public static bool GetMouseButton(int b) { return V != null ? b < 3 && V.Mouse[b] : Input.GetMouseButton(b); }
        public static bool GetMouseButtonDown(int b) { return V != null ? b < 3 && V.MouseDown[b] : Input.GetMouseButtonDown(b); }
        public static Vector3 mousePosition { get { return V != null ? (Vector3)V.Screen : Input.mousePosition; } }
        public static bool anyKeyDown { get { return V != null ? V.AnyDown : Input.anyKeyDown; } }
        public static float GetAxis(string axis) { return V != null ? 0f : Input.GetAxis(axis); }
    }
}
