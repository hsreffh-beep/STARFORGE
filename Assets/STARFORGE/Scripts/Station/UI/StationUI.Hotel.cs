using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The Infinite Dormitories' check-in (BM HilbertsHotelCheckout): the room number, the room kinds by BM category with
    /// a picture of each room (rendered from its map at import), the rooms already taken. "Войти" takes you in.
    /// </summary>
    public partial class StationUI
    {
        ItemEntity hotelSphere;
        string hotelCategory = "", hotelPick, hotelNote, hotelNumber = "1";
        Vector2 hotelScroll;
        readonly Dictionary<string, Texture2D> hotelPreview = new Dictionary<string, Texture2D>();
        static readonly string[] HotelCategories = { "", "Apartment", "Station", "Beach", "Winter", "Special", "Misc" };
        static readonly string[] HotelCategoryNames = { "Все", "Апартаменты", "Станция", "Пляж", "Зима", "Особые", "Разное" };

        public void OpenHotel(ItemEntity sphere)
        {
            hotelSphere = sphere;
            hotelNote = null;
            if (hotelPick == null) { List<HotelRoom> t = Sim.HotelTemplates(); if (t.Count > 0) hotelPick = t[0].id; }
        }

        Texture2D HotelPreview(HotelRoom r)
        {
            Texture2D t;
            if (hotelPreview.TryGetValue(r.preview, out t)) return t;
            t = Resources.Load<Texture2D>("Stations/" + Sim.Map.File.StationId + "/" + r.preview);
            if (t != null) t.filterMode = FilterMode.Point;
            hotelPreview[r.preview] = t;
            return t;
        }

        void DrawHotel(StationSim sim)
        {
            CrewMember me = sim.Player;
            if (hotelSphere == null || me == null || (hotelSphere.Pos - me.Position).magnitude > 2.2f || me.Dead) { hotelSphere = null; return; }
            Rect r = new Rect((W - 960) * 0.5f, 70, 960, Mathf.Min(H - 110, 640));
            r = Movable("hotel0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "Бесконечные дормы — отель Гильберта", UITheme.Teal);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { hotelSphere = null; return; }
            float y = r.y + 46;
            // the number and the way in
            GUI.Label(new Rect(r.x + 18, y + 4, 140, 22), "Номер комнаты:", theme.Small);
            hotelNumber = GUI.TextField(new Rect(r.x + 150, y, 110, 28), hotelNumber, 6, theme.Field);
            int number;
            bool numOk = int.TryParse(hotelNumber, out number) && number >= 1;
            HotelRoom taken = numOk ? sim.HotelRoomOfNumber(number) : null;
            HotelRoom pick = sim.HotelTemplates().Find(t => t.id == hotelPick);
            string what = !numOk ? UITheme.Colored("введите номер от 1", UITheme.Red)
                        : taken != null ? UITheme.Colored("комната " + number + " уже есть: " + taken.name + " — войдёте в неё", UITheme.Teal)
                        : pick != null ? "новая комната: " + pick.name + " (свободно копий: " + sim.HotelFreeCopies(pick.id) + ")" : UITheme.Colored("выберите вид комнаты", UITheme.Dim);
            GUI.Label(new Rect(r.x + 272, y + 4, r.width - 460, 22), what, theme.Small);
            GUI.enabled = numOk && (taken != null || pick != null);
            if (GUI.Button(new Rect(r.xMax - 176, y - 2, 156, 32), "Войти", theme.ButtonPrimary))
            {
                hotelNote = sim.HotelEnter(me, number, pick != null ? pick.id : "", me.Position);
                game.Sound.Whoosh();
                if (sim.HotelRoomAt(me.Position) != null) { Toast(hotelNote); hotelSphere = null; GUI.enabled = true; return; }
            }
            GUI.enabled = true;
            y += 40;
            if (hotelNote != null) { GUI.Label(new Rect(r.x + 18, y, r.width - 36, 20), UITheme.Colored(hotelNote, UITheme.Amber), theme.Small); }
            y += 22;
            // categories (BM GHC_*)
            float tx = r.x + 18;
            for (int i = 0; i < HotelCategories.Length; i++)
            {
                Rect tr = new Rect(tx, y, 116, 28);
                if (GUI.Button(tr, HotelCategoryNames[i], hotelCategory == HotelCategories[i] ? theme.ButtonPrimary : theme.Button)) { hotelCategory = HotelCategories[i]; hotelScroll = Vector2.zero; }
                tx += 122;
            }
            y += 38;
            // the room kinds with their pictures; the taken rooms on the right
            Rect list = new Rect(r.x + 14, y, r.width - 270, r.yMax - y - 14);
            Rect side = new Rect(list.xMax + 10, y, r.xMax - list.xMax - 24, list.height);
            List<HotelRoom> kinds = sim.HotelTemplates().FindAll(t => hotelCategory == "" || t.category == hotelCategory);
            const float CardW = 216f, CardH = 250f;
            int cols = Mathf.Max(1, (int)((list.width - 20) / (CardW + 10)));
            int rows = (kinds.Count + cols - 1) / cols;
            hotelScroll = GUI.BeginScrollView(list, hotelScroll, new Rect(0, 0, list.width - 20, rows * (CardH + 10)));
            for (int i = 0; i < kinds.Count; i++)
            {
                HotelRoom k = kinds[i];
                Rect card = new Rect((i % cols) * (CardW + 10), (i / cols) * (CardH + 10), CardW, CardH);
                bool sel = k.id == hotelPick;
                UIKit.Draw9(card, sel ? UIKit.SlotHot : UIKit.Slot, 9f);
                Texture2D pv = HotelPreview(k);
                Rect pic = new Rect(card.x + 8, card.y + 8, CardW - 16, CardW - 16);
                if (pv != null) GUI.DrawTexture(pic, pv, ScaleMode.ScaleToFit);
                else GUI.Label(pic, UITheme.Colored("нет картинки", UITheme.Dim), theme.Center);
                int free = sim.HotelFreeCopies(k.id);
                GUI.Label(new Rect(card.x + 10, card.yMax - 40, CardW - 20, 18), "<b>" + k.name + "</b>", MiniL());
                GUI.Label(new Rect(card.x + 10, card.yMax - 22, CardW - 20, 16), UITheme.Colored(HotelCategoryName(k.category) + " · " + k.w + "×" + k.h + " · свободно " + free, free > 0 ? UITheme.Dim : UITheme.Red), MiniL());
                if (GUI.Button(card, GUIContent.none, GUIStyle.none)) { hotelPick = k.id; game.Sound.Click(); }
            }
            GUI.EndScrollView();
            UIKit.Panel9(side);
            float sy = side.y + 10;
            GUI.Label(new Rect(side.x + 12, sy, side.width - 24, 20), "<b>Занятые комнаты</b>", theme.Small); sy += 24;
            List<KeyValuePair<int, HotelRoom>> takenRooms = sim.HotelTaken();
            if (takenRooms.Count == 0) GUI.Label(new Rect(side.x + 12, sy, side.width - 24, 40), UITheme.Colored("Пока ни одной. Новый номер — новая комната; тот же номер всегда ведёт в неё же.", UITheme.Dim), MiniL());
            foreach (KeyValuePair<int, HotelRoom> kv in takenRooms)
            {
                if (sy > side.yMax - 24) break;
                int inside = sim.OccupantsOf(kv.Value);
                if (GUI.Button(new Rect(side.x + 10, sy, side.width - 20, 24), "№" + kv.Key + " · " + kv.Value.name + (inside > 0 ? " · внутри " + inside : ""), theme.Button)) hotelNumber = kv.Key.ToString();
                sy += 28;
            }
        }

        static string HotelCategoryName(string c)
        {
            int i = System.Array.IndexOf(HotelCategories, c);
            return i >= 0 ? HotelCategoryNames[i] : c;
        }
    }
}
