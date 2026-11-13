"""What BM shows for an item that is switched on (energy weapons, telescopic batons), shared by import_uses.py (the
item's picture) and import_inhands.py (the in-hand strip).

/obj/item/melee/transforming: icon_state_on, whose root default is "axe1" (the energy axe) - a subtype that does not
set its own keeps it only if it is an axe; energy weapons with a sword_color show "sword[sword_color]" (energy.dm
transform_weapon); swords pick a colour at Initialize (red when nothing is set). The in-hand look follows icon_state
unless item_state is set. Telescopic batons: on_icon_state, on_item_state (misc.dm).
"""


def on_state_candidates(db, t, st):
    S = lambda raw: db.string(raw) if raw else None
    own = S(db.var(t, "icon_state_on"))
    if own == "axe1" and not t.startswith("/obj/item/melee/transforming/energy/axe"):
        own = None
    out = [own]
    if t.startswith("/obj/item/melee/transforming/energy") and not t.startswith("/obj/item/melee/transforming/energy/axe"):
        color = S(db.var(t, "sword_color"))
        explicit_null = (db.var(t, "sword_color") or "").strip() == "null" and t.endswith("/saw")
        if not color and t.startswith("/obj/item/melee/transforming/energy/sword") and not explicit_null and not own:
            color = "red"
        if color:
            out.append("sword" + color)
    out += [S(db.var(t, "on_icon_state")), st + "-on", st + "_on", st + "_active", (st[:-1] + "1") if st.endswith("0") else None]
    return [c for c in out if c]


def inhand_on_candidates(db, t, st):
    """The in-hand state when switched on: on_item_state, a fixed item_state, else the on icon_state."""
    S = lambda raw: db.string(raw) if raw else None
    if t.startswith("/obj/item/melee/classic_baton/telescopic"):
        return [c for c in [S(db.var(t, "on_item_state"))] if c]
    if not t.startswith("/obj/item/melee/transforming"):
        return []
    fixed = S(db.var(t, "item_state"))
    return [fixed] if fixed else on_state_candidates(db, t, st)
