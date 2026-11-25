using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM Hilbert's hotel, the Infinite Dormitories (modular_bluemoon/code/modules/hilbertshotel): the bluespace sphere
    /// takes you to a room by its number. A new number gets a room of the template you pick (BM map_template/hilbertshotel:
    /// apartments, beach, winter, dojo, sauna...); the same number always leads back to that room, with whatever was left
    /// in it (BM stores a room when everyone is out). The room's door leads back to where you came from. Rooms are laid
    /// on the map by import_station (stamp_hotel), several copies of each template; a number keeps its copy for the round.
    /// </summary>
    public partial class StationSim
    {
        public const string HotelSphere = "/obj/item/hilbertshotel";
        readonly Dictionary<int, HotelRoom> hotelByNumber = new Dictionary<int, HotelRoom>();
        readonly Dictionary<HotelRoom, int> hotelNumberOf = new Dictionary<HotelRoom, int>();
        readonly Dictionary<CrewMember, Vector2> hotelReturn = new Dictionary<CrewMember, Vector2>();
        HashSet<int> hotelDoors;

        /// <summary>A room put away (BM hilbertshotel storeRoom): its template and the things left in it, by their spot.</summary>
        class StoredRoom { public string Template; public readonly List<string> Types = new List<string>(); public readonly List<Vector2> At = new List<Vector2>(); public readonly List<int> Amount = new List<int>(); }
        readonly Dictionary<int, StoredRoom> hotelStored = new Dictionary<int, StoredRoom>();
        readonly Dictionary<HotelRoom, float> hotelUsedAt = new Dictionary<HotelRoom, float>();
        public int HotelStoredCount { get { return hotelStored.Count; } }

        /// <summary>The Infinite Dormitories never run out (BM stores a room when everyone has left and loads it back by its
        /// number): a free copy of the template, else the copy of that template nobody is in that was left longest ago,
        /// whose things are put away under its number first.</summary>
        HotelRoom TakeHotelCopy(string templateId)
        {
            HotelRoom free = null, oldest = null;
            float oldestAt = float.MaxValue;
            foreach (HotelRoom r in HotelRooms)
            {
                if (r.id != templateId) continue;
                if (!hotelNumberOf.ContainsKey(r)) { free = r; break; }
                if (OccupantsOf(r) > 0) continue;
                float at;
                if (!hotelUsedAt.TryGetValue(r, out at)) at = 0f;
                if (at < oldestAt) { oldestAt = at; oldest = r; }
            }
            if (free != null) return free;
            if (oldest == null) return null;
            StoreHotelRoom(oldest);
            return oldest;
        }

        void StoreHotelRoom(HotelRoom r)
        {
            int number = hotelNumberOf[r];
            StoredRoom st = new StoredRoom { Template = r.id };
            foreach (ItemEntity e in Items.ToArray())
            {
                if (e.Holder != null || e.Container != null || e.InItem != null || HotelRoomAt(e.Pos) != r) continue;
                st.Types.Add(e.Def.type); st.At.Add(e.Pos - new Vector2(r.x, r.y)); st.Amount.Add(e.Amount);
                Destroy(e);
            }
            hotelStored[number] = st;
            hotelByNumber.Remove(number);
            hotelNumberOf.Remove(r);
        }

        void RestoreHotelRoom(HotelRoom r, StoredRoom st)
        {
            // the copy may still hold the previous number's leftovers' places: what lies there now is cleared first
            foreach (ItemEntity e in Items.ToArray())
                if (e.Holder == null && e.Container == null && e.InItem == null && HotelRoomAt(e.Pos) == r) Destroy(e);
            for (int k = 0; k < st.Types.Count; k++)
            {
                ItemEntity e = SpawnItem(st.Types[k], new Vector2(r.x, r.y) + st.At[k]);
                if (e != null && st.Amount[k] > 1) e.Amount = st.Amount[k];
            }
        }

        public static bool IsHotelSphere(ItemDef d) { return d != null && d.type.StartsWith(HotelSphere); }

        public HotelRoom[] HotelRooms { get { return Map.File.hotel ?? new HotelRoom[0]; } }

        /// <summary>One entry per template (its first copy): what the picker shows.</summary>
        public List<HotelRoom> HotelTemplates()
        {
            List<HotelRoom> l = new List<HotelRoom>();
            foreach (HotelRoom r in HotelRooms) if (r.copy == 0) l.Add(r);
            return l;
        }

        public HotelRoom HotelRoomOfNumber(int number) { HotelRoom r; return hotelByNumber.TryGetValue(number, out r) ? r : null; }

        /// <summary>Rooms taken this round: number, the room, who is in it now.</summary>
        public List<KeyValuePair<int, HotelRoom>> HotelTaken()
        {
            List<KeyValuePair<int, HotelRoom>> l = new List<KeyValuePair<int, HotelRoom>>(hotelByNumber);
            l.Sort((a, b) => a.Key.CompareTo(b.Key));
            return l;
        }

        public int HotelFreeCopies(string templateId)
        {
            int n = 0;
            foreach (HotelRoom r in HotelRooms) if (r.id == templateId && !hotelNumberOf.ContainsKey(r)) n++;
            return n;
        }

        public HotelRoom HotelRoomAt(Vector2 pos)
        {
            int x = Mathf.FloorToInt(pos.x), y = Mathf.FloorToInt(pos.y);
            foreach (HotelRoom r in HotelRooms) if (x >= r.x && x < r.x + r.w && y >= r.y && y < r.y + r.h) return r;
            return null;
        }

        public int OccupantsOf(HotelRoom r)
        {
            int n = 0;
            foreach (CrewMember c in Crew) if (!c.Dead && HotelRoomAt(c.Position) == r) n++;
            return n;
        }

        public bool HotelDoorAt(Int2 cell)
        {
            if (hotelDoors == null)
            {
                hotelDoors = new HashSet<int>();
                foreach (HotelRoom r in HotelRooms)
                    for (int i = 0; i + 1 < r.doors.Length; i += 2) hotelDoors.Add(r.doors[i] + r.doors[i + 1] * Map.Width);
            }
            return hotelDoors.Contains(cell.x + cell.y * Map.Width);
        }

        /// <summary>BM promptAndCheckIn / sendToNewRoom / sendToRoom: a number already taken leads to its room (whatever
        /// template is picked); a new one takes a free copy of the picked template.</summary>
        public string HotelEnter(CrewMember c, int number, string templateId, Vector2 from)
        {
            if (c == null || c.Dead) return "Нет.";
            if (number < 1 || number > 999999) return "Номер комнаты — от 1 до 999999.";
            HotelRoom room;
            if (!hotelByNumber.TryGetValue(number, out room))
            {
                StoredRoom stored;
                bool back = hotelStored.TryGetValue(number, out stored);
                string tpl = back ? stored.Template : templateId;
                if (!HotelTemplates().Exists(t => t.id == tpl)) return "Выберите вид комнаты.";
                room = TakeHotelCopy(tpl);
                if (room == null) return "Во всех комнатах этого вида сейчас кто-то есть — выберите другой вид или подождите.";
                hotelByNumber[number] = room;
                hotelNumberOf[room] = number;
                if (back) { RestoreHotelRoom(room, stored); hotelStored.Remove(number); }
            }
            hotelUsedAt[room] = Elapsed;
            if (HotelRoomAt(c.Position) == null) hotelReturn[c] = from;
            Teleport(c, new Vector2(room.landX + 0.5f, room.landY + 0.5f));
            Sfx("sparks1", c.Position);
            return "Комната " + number + ": " + room.name + ".";
        }

        /// <summary>The room's door: back to where you came in (BM: the hotel door returns you to the sphere).</summary>
        public string HotelLeave(CrewMember c)
        {
            if (HotelRoomAt(c.Position) == null) return null;
            Vector2 back;
            if (!hotelReturn.TryGetValue(c, out back))
            {
                ItemEntity sphere = Items.Find(e => IsHotelSphere(e.Def) && e.Holder == null && HotelRoomAt(e.Pos) == null);
                back = sphere != null ? sphere.Pos + new Vector2(0f, -1f) : c.Position;
            }
            hotelReturn.Remove(c);
            Teleport(c, back);
            Sfx("sparks1", c.Position);
            return "Вы выходите из комнаты.";
        }
    }
}
