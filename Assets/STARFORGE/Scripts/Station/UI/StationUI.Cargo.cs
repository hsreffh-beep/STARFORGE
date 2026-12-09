using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public partial class StationUI
    {
        string cargoGroup;
        string cargoReason = "";
        bool showCargoRequests;
        internal bool showCargoFlight;
        Vector2 cargoScroll;

        void DrawCargo(Machine console, Rect b)
        {
            CrewMember player = Sim.Player;
            bool canOrder = Sim.CanOrderCargo(player, console);
            int blocked = Sim.BlockedCargoDeliveries;
            string waiting = blocked > 0 ? "   " + UITheme.Colored("Ждут разгрузки: " + blocked, UITheme.Amber) : "";
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Бюджет: <b>" + Sim.CargoBudget + " кр.</b>   В пути: "
                + (Sim.PendingDeliveries - blocked) + waiting, theme.Label);
            bool dispatch = console != null && console.Type != null && !console.Type.StartsWith("/obj/machinery/computer/cargo/request");
            for (int tab = 0; tab < 2; tab++)
            {
                bool requests = tab == 1;
                string title = requests ? "Заявки (" + Sim.CargoRequests.Count + ")" : "Каталог";
                if (GUI.Button(new Rect(b.x + tab * 148f, b.y + 25f, 142f, 26f), title,
                    !showCargoFlight && requests == showCargoRequests ? theme.TabActive : theme.Tab) && (showCargoFlight || requests != showCargoRequests))
                {
                    showCargoFlight = false;
                    showCargoRequests = requests;
                    cargoScroll = Vector2.zero;
                }
            }
            if (dispatch && GUI.Button(new Rect(b.x + 296f, b.y + 25f, 142f, 26f), "Рейс", showCargoFlight ? theme.TabActive : theme.Tab))
                showCargoFlight = true;
            b.yMin += 59f;
            if (dispatch && showCargoFlight)
            {
                var ship = Sim.ShuttleOfKind("cargo");
                if (ship == null) { GUI.Label(b, "На станции нет грузового шаттла.", theme.Label); return; }
                bool away = ship.Mode == ShuttleMode.Away;
                string status = ship.Mode == ShuttleMode.Docked ? "У причала" : away ? "На ЦентКоме" : "В пути";
                GUI.Label(new Rect(b.x,b.y,b.width,30), "Шаттл снабжения · " + status, theme.H2);
                GUI.Label(new Rect(b.x,b.y+38,b.width,28), "Груз на палубе: " + Sim.FreightOnDeck(ship) + "   Пассажиры: " + Sim.Passengers(ship).Count, theme.Label);
                GUI.Label(new Rect(b.x,b.y+75,b.width,48), "ЦентКом заберёт весь груз на палубе, включая непродаваемые предметы.", WrappingLabel(theme.Small));
                GUI.enabled = canOrder && game.NetRole != NetRole.Client && Sim.PendingDeliveries == 0 && (away || (ship.Mode == ShuttleMode.Docked && Sim.Passengers(ship).Count == 0));
                if (GUI.Button(new Rect(b.x,b.y+130,210,32), away ? "Вызвать" : "Отправить", theme.ButtonPrimary))
                    Toast(Sim.CargoFlight(player,console,away) ?? "Команда принята.");
                GUI.enabled = true;
                GUI.Label(new Rect(b.x,b.y+180,b.width,60), game.NetRole == NetRole.Client ? "Управление рейсом доступно на хосте." : Sim.CargoReceipt ?? "Квитанций рейса пока нет.", WrappingLabel(theme.Small));
                return;
            }
            if (showCargoRequests) DrawCargoRequests(console, b, player, canOrder);
            else DrawCargoCatalogue(b, player, canOrder);
        }

        void DrawCargoCatalogue(Rect b, CrewMember player, bool canOrder)
        {
            List<string> groups = new List<string>();
            foreach (CargoPack p in Sim.CargoPacks) if (!groups.Contains(p.Group)) groups.Add(p.Group);
            if (cargoGroup == null || !groups.Contains(cargoGroup)) cargoGroup = groups.Count > 0 ? groups[0] : "";

            float gx = b.x, gy = b.y;
            foreach (string g in groups)
            {
                float w = Mathf.Min(b.width, Mathf.Max(70f, theme.Button.CalcSize(new GUIContent(g)).x + 12f));
                if (gx > b.x && gx + w > b.xMax) { gx = b.x; gy += 26f; }
                if (GUI.Button(new Rect(gx, gy, w, 24f), g, cargoGroup == g ? theme.TabActive : theme.Tab) && cargoGroup != g)
                {
                    cargoGroup = g;
                    cargoScroll = Vector2.zero;
                }
                gx += w + 4f;
            }
            if (!canOrder)
            {
                gy += 30f;
                GUI.Label(new Rect(b.x, gy, 190f, 23f), "Комментарий к заявке", theme.Small);
                cargoReason = GUI.TextField(new Rect(b.x + 170f, gy, b.width - 170f, 23f), cargoReason, 120, theme.Field);
            }
            List<CargoPack> shown = Sim.CargoPacks.FindAll(p => p.Group == cargoGroup);
            Rect view = new Rect(b.x, gy + 30f, b.width, Mathf.Max(1f, b.yMax - gy - 30f));
            float rowWidth = view.width - 20f, titleWidth = rowWidth - 238f;
            GUIStyle title = WrappingLabel(theme.Small);
            float[] heights = new float[shown.Count];
            float total = 0f;
            for (int i = 0; i < shown.Count; i++)
            {
                heights[i] = Mathf.Max(36f, title.CalcHeight(new GUIContent(CargoPackLabel(shown[i])), titleWidth) + 14f);
                total += heights[i] + 4f;
            }
            cargoScroll = GUI.BeginScrollView(view, cargoScroll, new Rect(0f, 0f, rowWidth, total));
            float y = 0f;
            for (int i = 0; i < shown.Count; i++)
            {
                CargoPack p = shown[i];
                Rect row = new Rect(0f, y, rowWidth, heights[i]);
                theme.BoxLight(row);
                GUI.Label(new Rect(10f, y + 7f, titleWidth, row.height - 14f), CargoPackLabel(p), title);
                if (!string.IsNullOrEmpty(p.Desc) && row.Contains(Event.current.mousePosition)) GUI.tooltip = p.Desc;
                GUI.Label(new Rect(row.xMax - 218f, y + 8f, 76f, 20f), p.Cost + " кр.", theme.Right);
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && (!canOrder || Sim.CargoBudget >= p.Cost);
                if (GUI.Button(new Rect(row.xMax - 134f, y + 5f, 126f, 26f), canOrder ? "Заказать" : "Подать заявку", theme.Button))
                {
                    if (canOrder) Toast(Sim.OrderCargo(p, player) ?? "Заказ принят, доставка примерно через 45 с.");
                    else
                    {
                        string problem = Sim.RequestCargo(p, player, cargoReason);
                        Toast(problem ?? "Заявка отправлена в отдел снабжения.");
                        if (problem == null) cargoReason = "";
                    }
                }
                GUI.enabled = enabled;
                y += row.height + 4f;
            }
            GUI.EndScrollView();
        }

        static string CargoPackLabel(CargoPack pack)
        {
            bool locked = (pack.Access != null && pack.Access.Length > 0) || (pack.AccessAny != null && pack.AccessAny.Length > 0);
            return (locked ? "[замок] " : "") + pack.Name;
        }

        void DrawCargoRequests(Machine console, Rect b, CrewMember player, bool canOrder)
        {
            var requests = Sim.CargoRequests;
            if (requests.Count == 0)
            {
                GUI.Label(new Rect(b.x, b.y, b.width, 24f), "Заявок на снабжение пока нет.", theme.Dimmed);
                return;
            }
            float rowWidth = b.width - 20f, textWidth = rowWidth - 276f;
            GUIStyle title = WrappingLabel(theme.H2), body = WrappingLabel(theme.Small);
            var lines = new (string note, float title, float body, float row)[requests.Count];
            float total = 0f;
            for (int i = 0; i < requests.Count; i++)
            {
                var req = requests[i];
                string note = req.Requester.Name + " · " + req.Pack.Cost + " кр.";
                if (req.Reason.Length != 0) note += "\n" + req.Reason;
                float th = title.CalcHeight(new GUIContent(req.Pack.Name), textWidth);
                float bh = body.CalcHeight(new GUIContent(note), textWidth);
                float rh = Mathf.Max(50f, th + bh + 16f);
                lines[i] = (note, th, bh, rh);
                total += rh + 4f;
            }

            cargoScroll = GUI.BeginScrollView(b, cargoScroll, new Rect(0f, 0f, rowWidth, total));
            float y = 0f;
            for (int i = 0; i < requests.Count; i++)
            {
                var req = requests[i];
                var line = lines[i];
                Rect row = new Rect(0f, y, rowWidth, line.row);
                theme.BoxLight(row);
                GUI.Label(new Rect(10f, y + 6f, textWidth, line.title), req.Pack.Name, title);
                GUI.Label(new Rect(10f, y + line.title + 8f, textWidth, line.body), line.note, body);
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && Sim.CargoBudget >= req.Pack.Cost;
                bool approve = canOrder && GUI.Button(new Rect(row.xMax - 256f, y + 10f, 120f, 26f), "Утвердить", theme.ButtonPrimary);
                GUI.enabled = enabled;
                bool remove = (canOrder || req.Requester == player)
                    && GUI.Button(new Rect(row.xMax - 128f, y + 10f, 120f, 26f), req.Requester == player ? "Отозвать" : "Отклонить", theme.Button);
                if (approve || remove)
                {
                    string problem = Sim.ResolveCargoRequest(req, player, approve, console);
                    Toast(problem ?? (approve ? "Заявка утверждена. Груз отправлен." : "Заявка снята."));
                    break;
                }
                y += row.height + 4f;
            }
            GUI.EndScrollView();
        }

        internal void DemoCargoRequests()
        {
            showCargoFlight = false;
            showCargoRequests = true;
            cargoScroll = Vector2.zero;
        }
    }
}
