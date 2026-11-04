"""Cyborg endoskeleton stages for STARFORGE (BM code/game/objects/items/robot/robot_parts.dm).

BM draws /obj/item/robot_suit as "robo_suit" plus a "<limb icon_state>+o" overlay for every part inside (update_overlays, in
the order l_arm, r_arm, chest, l_leg, r_leg, head). Parts go in in any order, so every combination gets its own item:
/obj/item/robot_suit/frame_<mask>, mask bits as in PARTS. import_content.py composites the overlays into the atlas.
"""

AUGMENTS = "icons/mob/augmentation/augments.dmi"
SUIT = "/obj/item/robot_suit"
# bit, bodypart type, overlay state — the bit order is the overlay order of update_overlays
PARTS = [
    (1, "/obj/item/bodypart/l_arm/robot", "borg_l_arm+o"),
    (2, "/obj/item/bodypart/r_arm/robot", "borg_r_arm+o"),
    (4, "/obj/item/bodypart/chest/robot", "borg_chest+o"),
    (8, "/obj/item/bodypart/l_leg/robot", "borg_l_leg+o"),
    (16, "/obj/item/bodypart/r_leg/robot", "borg_r_leg+o"),
    (32, "/obj/item/bodypart/head/robot", "borg_head+o"),
]


def SYNTHETIC_ITEMS(db, root):
    out = []
    for mask in range(1, 64):
        have = [p for p in PARTS if mask & p[0]]
        left = 6 - len(have)
        out.append({"type": SUIT + "/frame_%d" % mask, "name": "cyborg endoskeleton",
                    "desc": "Эндоскелет киборга: " + ("все части на месте — вставьте ММИ с мозгом." if left == 0 else "не хватает частей: %d." % left),
                    "icon": AUGMENTS, "state": "robo_suit", "overlays": [p[2] for p in have], "slot": "", "kind": "robotics"})
    return out
