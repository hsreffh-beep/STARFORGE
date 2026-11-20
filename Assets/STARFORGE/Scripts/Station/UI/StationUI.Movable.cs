﻿using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Windows that can be moved out of the way: a panel drawn through Movable(key, rect) is dragged by its title strip
    /// (UIKit.Movable: the top 36 px, away from the close button; right click on the title puts it back), stays where it
    /// was put (PlayerPrefs) and never leaves the screen.
    /// </summary>
    public partial class StationUI
    {
        Rect Movable(string key, Rect r)
        {
            Rect m = UIKit.Movable(key, r, 36f, 48f, W, H);
            if (UIKit.Dragging(key) && Event.current.type == EventType.Repaint)
                theme.Fill(new Rect(m.x, m.y - 2f, m.width, 2f), Enamel.Amber);   // the one being moved
            return m;
        }
    }
}
