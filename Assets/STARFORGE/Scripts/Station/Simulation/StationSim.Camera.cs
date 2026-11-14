using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The camera and the price tagger of BM:
    ///  • camera (modules/photography/camera/camera.dm): pictures_max 10, a click anywhere in view takes a picture of the
    ///    (2 × size + 1)² metres around it (picture_size 2: 5 × 5) — a photo comes out into the hand with what it shows:
    ///    every person in the frame as get_photo_description puts it (name, what they hold, lying, hurt, dead); cooldown
    ///    6.4 s; the flash lights the frame; a film cartridge refills an empty camera;
    ///  • price tagger (modular_bluemoon vending): Z sets the price, a click on an item sticks it on (custom_price).
    /// ItemEntity: Papers = pictures left (−1: a full camera), ReadyAt = the next shot, Rounds = a price tagger's price.
    /// </summary>
    public partial class StationSim
    {
        public const int CameraPictures = 10, CameraPictureSize = 2;
        public const float CameraCooldown = 6.4f;

        public static bool IsCamera(ItemDef d) { return d != null && (d.type == "/obj/item/camera" || d.type.StartsWith("/obj/item/camera/")) && !d.type.StartsWith("/obj/item/camera/siliconcam") && !d.type.StartsWith("/obj/item/camera_film"); }
        public static bool IsPhoto(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/photo"); }
        public static bool IsPriceTagger(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/price_tagger"); }

        public int PicturesLeft(ItemEntity cam) { if (cam.Papers < 0) cam.Papers = CameraPictures; return cam.Papers; }

        /// <summary>captureimage + printpicture.</summary>
        public string TakePhoto(CrewMember c, Vector2 target)
        {
            ItemEntity cam = c.HeldItem;
            if (cam == null || !IsCamera(cam.Def)) return null;
            if (PicturesLeft(cam) <= 0) return "Кончилась плёнка!";
            if (Elapsed < cam.ReadyAt) return "Вспышка ещё заряжается.";
            if (!CanSee(c.Position, target, 9f)) return "Отсюда не видно.";
            Int2 t = Cell(target);
            int size = CameraPictureSize;
            StringBuilder desc = new StringBuilder("Это фото участка " + (size * 2 + 1) + " на " + (size * 2 + 1) + " метров");
            StationArea a = Map.AreaAt(t.x, t.y);
            if (a != null) desc.Append(" — " + a.name);
            desc.Append(".");
            foreach (CrewMember o in Crew)
            {
                Int2 oc = o.Cell;
                if (Mathf.Abs(oc.x - t.x) > size || Mathf.Abs(oc.y - t.y) > size || !CanSee(c.Position, o.Position, 12f)) continue;
                desc.Append(" " + PhotoDescription(o));
            }
            Effect("flash", target, target, Color.white, 0.25f);
            Sfx("camera", c.Position);
            ItemEntity photo = SpawnItem("/obj/item/photo", c.Position);
            if (photo == null) return null;
            photo.Text = desc.ToString();
            cam.Papers--;
            cam.ReadyAt = Elapsed + CameraCooldown;
            if (c.Hands[1 - c.ActiveHand] == null) { RemoveFromCell(photo); photo.Holder = c; c.Hands[1 - c.ActiveHand] = photo; }
            return "Щёлк! Осталось снимков: " + cam.Papers + ".";
        }

        /// <summary>mob get_photo_description.</summary>
        string PhotoDescription(CrewMember o)
        {
            string s = "Вы видите " + VisibleName(o);
            ItemEntity h = o.HeldItem;
            if (h != null) s += " с " + ItemName(h) + " в руке";
            if (o.Dead) s += ", похоже, мёртв";
            else if (o.Lying) s += ", лежит";
            if (!o.Dead && o.Damage > 40f) s += ", выглядит раненым";
            return s + ".";
        }

        /// <summary>attackby camera_film: an empty camera takes a new cartridge.</summary>
        public string LoadCameraFilm(CrewMember c, ItemEntity cam, ItemEntity film)
        {
            if (PicturesLeft(cam) > 0) return "В камере ещё есть плёнка!";
            Destroy(film);
            cam.Papers = CameraPictures;
            return "Вы вставляете картридж плёнки.";
        }

        // ------------------------------------------------------------ price tagger

        public int TaggerPrice(ItemEntity tagger) { if (tagger.Rounds <= 0) tagger.Rounds = 1; return tagger.Rounds; }

        public string SetTaggerPrice(ItemEntity tagger, int price)
        {
            tagger.Rounds = Mathf.Clamp(price, 1, 100000);
            return "Оценщик будет ставить ценник в " + tagger.Rounds + " кр.";
        }

        public string TagPrice(CrewMember c, ItemEntity tagger, ItemEntity item)
        {
            item.Price = TaggerPrice(tagger);
            return "Вы проставили ценник на " + ItemName(item) + " в " + item.Price + " кр.";
        }
    }
}
