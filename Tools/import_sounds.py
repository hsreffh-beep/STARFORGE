"""Copies the BlueMoon sound effects STARFORGE uses into Resources/Sounds (CC BY-SA 3.0, see ART_CREDITS_STATION.md).

Usage: python -E Tools/import_sounds.py <BlueMoon root> <Unity Resources dir>
A name ending in a digit is one variant of a group: the game picks punch1..punch4 at random for "punch".
"""
import os, shutil, sys

ROOT, RES = sys.argv[1], sys.argv[2]
OUT = os.path.join(RES, "Sounds")
os.makedirs(OUT, exist_ok=True)

SOUNDS = {
    "drink": "items/drink.ogg", "eat": "items/eatfood.ogg",
    "femur": "effects/femur_breaker.ogg", "ignite": "effects/fuse.ogg",
    "explosion1": "effects/Explosion1.ogg", "explosion2": "effects/Explosion2.ogg", "explosion3": "effects/explosion3.ogg",
    "explosionfar": "effects/explosionfar.ogg", "bang": "effects/bang.ogg", "bamf": "effects/bamf.ogg", "meteorimpact": "effects/meteorimpact.ogg",
    "sparks1": "effects/sparks1.ogg", "sparks2": "effects/sparks2.ogg", "sparks3": "effects/sparks3.ogg",
    "clang1": "effects/clang1.ogg", "clang2": "effects/clang2.ogg", "clangsmall1": "effects/clangsmall1.ogg", "clangsmall2": "effects/clangsmall2.ogg",
    "picaxe1": "effects/picaxe1.ogg", "picaxe2": "effects/picaxe2.ogg", "picaxe3": "effects/picaxe3.ogg", "break_stone": "effects/break_stone.ogg",
    "bodyfall1": "effects/bodyfall1.ogg", "bodyfall2": "effects/bodyfall2.ogg", "bodyfall3": "effects/bodyfall3.ogg",
    "parry": "weapons/parry.ogg", "block1": "block_parry/block_metal1.ogg", "block2": "block_parry/block_wood1.ogg",
    "rustle1": "effects/rustle1.ogg", "rustle2": "effects/rustle2.ogg", "rustle3": "effects/rustle3.ogg",
    # combat
    "punch1": "weapons/punch1.ogg", "punch2": "weapons/punch2.ogg", "punch3": "weapons/punch3.ogg", "punch4": "weapons/punch4.ogg",
    "punchmiss": "weapons/punchmiss.ogg", "swing": "weapons/thudswoosh.ogg",
    "genhit1": "weapons/genhit1.ogg", "genhit2": "weapons/genhit2.ogg", "genhit3": "weapons/genhit3.ogg",
    "baton": "weapons/Egloves.ogg", "disabler": "weapons/taser2.ogg", "laser": "weapons/Laser.ogg", "taserhit": "weapons/taserhit.ogg",
    "handcuffs": "weapons/handcuffs.ogg", "tap": "weapons/tap.ogg", "slap": "weapons/slap.ogg",
    "bodyfall1": "effects/bodyfall1.ogg", "bodyfall2": "effects/bodyfall2.ogg", "bodyfall3": "effects/bodyfall3.ogg", "bodyfall4": "effects/bodyfall4.ogg",
    "crack1": "effects/wounds/crack1.ogg", "crack2": "effects/wounds/crack2.ogg", "blood1": "effects/wounds/blood1.ogg", "blood2": "effects/wounds/blood2.ogg",
    # voices
    "oof": "voice/oof.ogg",
    "gasp_m1": "voice/gasp_male1.ogg", "gasp_m2": "voice/gasp_male2.ogg", "gasp_m3": "voice/gasp_male3.ogg", "gasp_m4": "voice/gasp_male4.ogg",
    "gasp_f1": "voice/gasp_female1.ogg", "gasp_f2": "voice/gasp_female2.ogg", "gasp_f3": "voice/gasp_female3.ogg", "gasp_f4": "voice/gasp_female4.ogg",
    "scream_m1": "voice/scream/scream_m1.ogg", "scream_m2": "voice/scream/scream_m2.ogg",
    "scream_f1": "voice/scream/scream_f1.ogg", "scream_f2": "voice/scream/scream_f2.ogg", "scream_f3": "voice/scream/scream_f3.ogg",
    "deathgasp1": "voice/deathgasp1.ogg", "deathgasp2": "voice/deathgasp2.ogg",
    # glass and structures
    "glassknock": "effects/Glassknock.ogg", "glasshit": "effects/Glasshit.ogg",
    "glassbreak1": "effects/Glassbr1.ogg", "glassbreak2": "effects/Glassbr2.ogg", "glassbreak3": "effects/Glassbr3.ogg",
    "grillehit": "effects/grillehit.ogg", "woodhit": "effects/woodhit.ogg",
    # machines
    "airlock_open": "machines/airlock.ogg", "airlock_close": "machines/AirlockClose.ogg", "door_open": "machines/door_open.ogg",
    "door_close": "machines/door_close.ogg", "denied": "machines/DeniedBeep.ogg", "blastdoor": "machines/blastdoor.ogg",
    "button": "machines/button.ogg", "closet_open": "machines/closet_open.ogg", "closet_close": "machines/closet_close.ogg",
    "vend": "machines/machine_vend.ogg", "terminal1": "machines/terminal_button01.ogg", "terminal2": "machines/terminal_button02.ogg",
    "terminal3": "machines/terminal_button03.ogg", "terminal_alert": "machines/terminal_alert.ogg",
    "keyboard1": "machines/computer/keyboard_clicks_1.ogg", "keyboard2": "machines/computer/keyboard_clicks_2.ogg",
    "bolts_down": "machines/BoltsDown.ogg", "bolts_up": "machines/BoltsUp.ogg", "defib": "machines/defib_zap.ogg",
    "defib_ok": "machines/defib_success.ogg", "defib_fail": "machines/defib_failed.ogg", "combat_on": "misc/ui_toggle.ogg",
    "combat_off": "misc/ui_toggleoff.ogg", "wirecut": "items/wirecutter.ogg", "screwdriver": "items/screwdriver.ogg",
    "crowbar": "items/crowbar.ogg", "multitool": "machines/twobeep.ogg", "zap": "machines/defib_zap.ogg",
    "step_floor1": "effects/footstep/floor1.ogg", "step_floor2": "effects/footstep/floor2.ogg", "step_floor3": "effects/footstep/floor3.ogg",
    "step_floor4": "effects/footstep/floor4.ogg", "step_floor5": "effects/footstep/floor5.ogg",
    "step_plating1": "effects/footstep/plating1.ogg", "step_plating2": "effects/footstep/plating2.ogg", "step_plating3": "effects/footstep/plating3.ogg",
    "step_carpet1": "effects/footstep/carpet1.ogg", "step_carpet2": "effects/footstep/carpet2.ogg", "step_carpet3": "effects/footstep/carpet3.ogg",
    # BM footstep families by the turf's footstep var (wood, grass, sand / rock, water, lava, catwalk)
    "step_wood1": "effects/footstep/wood1.ogg", "step_wood2": "effects/footstep/wood2.ogg", "step_wood3": "effects/footstep/wood3.ogg", "step_wood4": "effects/footstep/wood4.ogg", "step_wood5": "effects/footstep/wood5.ogg",
    "step_grass1": "effects/footstep/grass1.ogg", "step_grass2": "effects/footstep/grass2.ogg", "step_grass3": "effects/footstep/grass3.ogg", "step_grass4": "effects/footstep/grass4.ogg",
    "step_sand1": "effects/footstep/asteroid1.ogg", "step_sand2": "effects/footstep/asteroid2.ogg", "step_sand3": "effects/footstep/asteroid3.ogg", "step_sand4": "effects/footstep/asteroid4.ogg", "step_sand5": "effects/footstep/asteroid5.ogg",
    "step_water1": "effects/footstep/water1.ogg", "step_water2": "effects/footstep/water2.ogg", "step_water3": "effects/footstep/water3.ogg", "step_water4": "effects/footstep/water4.ogg",
    "step_lava1": "effects/footstep/lava1.ogg", "step_lava2": "effects/footstep/lava2.ogg", "step_lava3": "effects/footstep/lava3.ogg",
    "step_catwalk1": "effects/footstep/catwalk1.ogg", "step_catwalk2": "effects/footstep/catwalk2.ogg", "step_catwalk3": "effects/footstep/catwalk3.ogg", "step_catwalk4": "effects/footstep/catwalk4.ogg", "step_catwalk5": "effects/footstep/catwalk5.ogg",
    "hiss": "machines/hiss.ogg", "ratchet": "items/Ratchet.ogg", "ping": "machines/ping.ogg", "chime": "machines/chime.ogg", "buzzsigh": "machines/buzz-sigh.ogg", "blender": "machines/blender.ogg", "juicer": "machines/juicer.ogg", "liveagain": "voice/liveagain.ogg",
    # telephones (modular_bluemoon/sound/machines/telephone)
    "telephone_ring": "../modular_bluemoon/sound/machines/telephone/telephone_ring.ogg", "phone_dial": "../modular_bluemoon/sound/machines/telephone/dial.ogg",
    "ring_outgoing": "../modular_bluemoon/sound/machines/telephone/ring_outgoing.ogg", "remote_pickup": "../modular_bluemoon/sound/machines/telephone/remote_pickup.ogg",
    "remote_hangup": "../modular_bluemoon/sound/machines/telephone/remote_hangup.ogg", "callstation_unavailable": "../modular_bluemoon/sound/machines/telephone/callstation_unavailable.ogg",
    "rtb_handset1": "../modular_bluemoon/sound/machines/telephone/rtb_handset_1.ogg", "rtb_handset2": "../modular_bluemoon/sound/machines/telephone/rtb_handset_2.ogg",
    "rtb_handset3": "../modular_bluemoon/sound/machines/telephone/rtb_handset_3.ogg", "rtb_handset4": "../modular_bluemoon/sound/machines/telephone/rtb_handset_4.ogg",
    "rtb_handset5": "../modular_bluemoon/sound/machines/telephone/rtb_handset_5.ogg",
    "talk_phone1": "../modular_bluemoon/sound/machines/telephone/talk_phone1.ogg", "talk_phone2": "../modular_bluemoon/sound/machines/telephone/talk_phone2.ogg",
    "talk_phone3": "../modular_bluemoon/sound/machines/telephone/talk_phone3.ogg", "talk_phone4": "../modular_bluemoon/sound/machines/telephone/talk_phone4.ogg",
    "talk_phone5": "../modular_bluemoon/sound/machines/telephone/talk_phone5.ogg", "talk_phone6": "../modular_bluemoon/sound/machines/telephone/talk_phone6.ogg",
    "talk_phone7": "../modular_bluemoon/sound/machines/telephone/talk_phone7.ogg",
    "firealarm": "../goon/sound/machinery/FireAlarm.ogg", "flash": "weapons/flash.ogg", "knock": "effects/Glassknock.ogg", "curtain": "effects/curtain.ogg", "auth": "machines/auth.ogg",
    # surgery
    "bonesetter": "surgery/retractor1.ogg", "bonegel": "surgery/organ1.ogg",
    # guns, grenades (v0.58)
    "gunshot1": "weapons/Gunshot.ogg", "gunshot2": "weapons/Gunshot2.ogg", "gunshot3": "weapons/Gunshot3.ogg", "gunshot4": "weapons/Gunshot4.ogg",
    "gunshot_smg": "weapons/Gunshot_smg.ogg", "shotgun": "weapons/gunshotshotgunshot.ogg", "dryfire": "weapons/empty.ogg",
    "magin1": "weapons/gun_magazine_insert_empty_1.ogg", "magin2": "weapons/gun_magazine_insert_empty_2.ogg",
    "magout1": "weapons/gun_magazine_remove_empty_1.ogg", "magout2": "weapons/gun_magazine_remove_empty_2.ogg",
    "bulletinsert": "weapons/bulletinsert.ogg", "flyby1": "weapons/bulletflyby.ogg", "flyby2": "weapons/bulletflyby2.ogg", "flyby3": "weapons/bulletflyby3.ogg",
    "armbomb": "weapons/armbomb.ogg", "flashbang": "weapons/flashbang.ogg", "empulse": "effects/EMPulse.ogg", "smoke": "effects/smoke.ogg",
    "glassdrop": "items/handling/drinkglass_drop.ogg", "glasspickup": "items/handling/drinkglass_pickup.ogg",
    # display cases (displaycase.dm): obj_break "shatter", trigger_alarm alert.ogg
    "shatter1": "effects/Glassbr1.ogg", "shatter2": "effects/Glassbr2.ogg", "shatter3": "effects/Glassbr3.ogg", "alert": "misc/alerts/alert.ogg",
    # pianos (instrument_data/piano.dm r3grand): the C samples BM pitch-shifts for the other keys
    "r3grand_36": "instruments/synthesis_samples/piano/fluid_piano/c2.ogg", "r3grand_48": "instruments/synthesis_samples/piano/fluid_piano/c3.ogg",
    "r3grand_60": "instruments/synthesis_samples/piano/fluid_piano/c4.ogg", "r3grand_72": "instruments/synthesis_samples/piano/fluid_piano/c5.ogg",
    "r3grand_84": "instruments/synthesis_samples/piano/fluid_piano/c6.ogg", "r3grand_96": "instruments/synthesis_samples/piano/fluid_piano/c7.ogg",
    "r3grand_108": "instruments/synthesis_samples/piano/fluid_piano/c8.ogg",
    # slipping and foam (turf handle_slip, effects_foam.dm)
    # playing cards (modules/cards)
    "carddraw": "items/carddraw.ogg", "cardshuffle": "items/cardshuffle.ogg",
    # pools (pool_main.dm, pool_drain.dm)
    "splash": "effects/splash.ogg", "watersplash": "effects/watersplash.ogg", "pooldrain": "effects/pooldrain.ogg", "fillingwatter": "effects/fillingwatter.ogg",
    "slip": "misc/slip.ogg", "bubbles": "effects/bubbles2.ogg", "spray3": "effects/spray3.ogg",
    "hyperspace_begin": "effects/hyperspace_begin.ogg", "hyperspace_progress": "effects/hyperspace_progress.ogg", "hyperspace_end": "effects/hyperspace_end.ogg",
}

n = 0
for name, rel in SOUNDS.items():
    src = os.path.join(ROOT, "sound", rel)
    if not os.path.isfile(src):
        print("missing", rel)
        continue
    shutil.copyfile(src, os.path.join(OUT, name + ".ogg"))
    n += 1
print("sounds:", n)
