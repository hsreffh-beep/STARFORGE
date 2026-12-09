using System.Collections.Generic;

namespace Starforge
{
    public partial class StationSim
    {
        public sealed class CargoRequest
        {
            public readonly CargoPack Pack;
            public readonly CrewMember Requester;
            public readonly string Reason;

            internal CargoRequest(CargoPack pack, CrewMember requester, string reason)
            {
                Pack = pack;
                Requester = requester;
                Reason = reason;
            }
        }

        readonly List<CargoRequest> cargoRequests = new List<CargoRequest>();
        public IReadOnlyList<CargoRequest> CargoRequests => cargoRequests;

        public bool CanOrderCargo(CrewMember who, Machine console = null)
        {
            // A public request terminal can only file requests, even with a Cargo ID.
            if (console != null && console.Type != null && console.Type.StartsWith("/obj/machinery/computer/cargo/request")) return false;
            return who != null && !who.Dead && (GodMode || who.Access.Has(31) || who.Access.Has(41) || who.Access.Has(20) || who.Access.Has(57));
        }

        public string RequestCargo(CargoPack pack, CrewMember who, string reason)
        {
            if (who == null || who.Dead) return "Заявку может подать только действующий член экипажа.";
            if (pack == null || pack.Cost < 0 || !CargoPacks.Contains(pack)) return "Такого груза нет в каталоге.";
            cargoRequests.Add(new CargoRequest(pack, who, (reason ?? "").Trim()));
            return null;
        }

        public string ResolveCargoRequest(CargoRequest request, CrewMember who, bool approve, Machine console = null)
        {
            if (request == null || !cargoRequests.Contains(request)) return "Эта заявка уже обработана.";
            if (!CanOrderCargo(who, console) && (approve || who != request.Requester || who.Dead))
                return "Нужен доступ снабжения на грузовом терминале.";
            if (approve)
            {
                string problem = OrderCargo(request.Pack, who);
                if (problem != null) return problem;
            }
            cargoRequests.Remove(request);
            return null;
        }
    }
}
