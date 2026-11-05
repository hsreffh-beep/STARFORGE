"""The antimatter engine (BM code/modules/power/antimatter): what import_content.py and import_station.py need from it.

The cargo crates of packs/engine.dm bring a control unit, reactor sections in packages and fuel jars. The control unit
is a machine in BM's crate; here it comes packed in an item that unfolds where it is used. Reactor sections draw
"shield_<dirs>" / "coreshield_<dirs>" by their neighbours (shielding.dm update_icon), so every state is a template.
The art is BlueMoon's (CC BY-SA 3.0), converted from the user's own checkout.
"""

ICON = "icons/obj/machines/antimatter.dmi"
CONTROL = "/obj/machinery/power/am_control_unit"
SHIELD = "/obj/machinery/am_shielding"


def EXTRA_ITEMS(root):
    return {"/obj/item/am_containment", "/obj/item/am_shielding_container", "/obj/item/tank/internals/plasma",
            # anomalies: the remote signaler, the analyzer, the one-use neutralizer and the cores they drop
            "/obj/item/assembly/signaler", "/obj/item/analyzer", "/obj/item/anomaly_neutralizer", "/obj/item/assembly/signaler/anomaly",
            "/obj/item/assembly/signaler/anomaly/flux", "/obj/item/assembly/signaler/anomaly/grav", "/obj/item/assembly/signaler/anomaly/pyro",
            "/obj/item/assembly/signaler/anomaly/bluespace", "/obj/item/assembly/signaler/anomaly/vortex"}


def SYNTHETIC_ITEMS(db, root):
    return [{"type": "/obj/item/am_control_unit_packed", "name": "packaged antimatter control unit",
             "desc": "Блок управления антиматерийным двигателем в транспортной упаковке. Используйте в руке там, где он должен стоять: рядом лягут секции реактора.",
             "icon": ICON, "state": "control", "slot": "", "kind": "", "wclass": 5}]


STRUCTURES = {CONTROL, SHIELD}

# extra templates: "<type>|<icon_state>" for every look of a reactor section and the running control unit
VARIANTS = [(SHIELD, "shield")] + [(SHIELD, "shield_%d" % d) for d in range(1, 16)] + \
           [(SHIELD, "coreshield_%d" % d) for d in range(1, 16)] + [(CONTROL, "control_on")]
