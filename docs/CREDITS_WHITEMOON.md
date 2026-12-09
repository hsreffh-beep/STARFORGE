# Графика WhiteMoon в STARFORGE

Файлы в `Assets/STARFORGE/Resources/Characters/adult_wm/` взяты из WhiteMoon-Station
(форк Skyrat-tg / /tg/station) и изменены для STARFORGE.

| Файлы STARFORGE | Исходник в WhiteMoon-Station |
| --- | --- |
| `icon_wand`, `icon_rope`, `icon_barrier` | `modular_skyrat/modules/modular_items/lewd_items/icons/obj/lewd_items/lewd_items.dmi` (`magicwand_off`, `shibari_rope`, `condom_pink_unused`) |
| `icon_vendor` | `modular_skyrat/modules/modular_items/lewd_items/icons/obj/lewd_structures/lustwish.dmi` (`lustwish`, кадр 0) |
| `breasts_pair/quad/sextuple` | `modular_skyrat/master_files/icons/mob/sprite_accessory/genitals/breasts_onmob.dmi` (`m_breasts_<форма>_2/4/7/10_FRONT`) |
| `penis_<вид>` | там же, `penis_onmob.dmi` (`m_penis_<вид>_1..5_0/1_FRONT[_primary/_secondary]`; tentacle — кадр 0) |
| `testicles` | там же, `testicles_onmob.dmi` (`m_testicles_pair_1/2/4/6/8_ADJ`) |
| `vulva_<вид>` | там же, `vagina_onmob.dmi` (`m_vagina_<вид>_0/1_FRONT[_primary/_secondary/_tertiary]`) |
| `belly` | `modular_zzplurt/icons/mob/human/genitals/belly.dmi` (`m_belly_pair_1/3/5/7_FRONT`) |
| `butt` | `modular_zzplurt/icons/mob/human/genitals/butt.dmi` (`m_butt_pair_2/4/6/8_ADJ_primary` + `_FRONT_primary`) |
| `icon_vibrator/dildo/fleshlight/feather/paddle` | `modular_skyrat/modules/modular_items/lewd_items/icons/obj/lewd_items/lewd_items.dmi` (`vibrator_pink_off`, `dildo_human`, `fleshlight_pink`, `feather`, `spankpad_pink`) |
| `icon_ballgag/blindfold/collar/headphones/mittens/shackles/straitjacket` | `.../lewd_items/icons/obj/lewd_clothing/*.dmi` (`ball_gag`, `kblindfold_pink`, `collar_red`, `kinkphones_pink_off`, `ballmittens`, `shackles_pink`, `latex_straight_jacket`) |
| `worn_*` | `.../lewd_items/icons/mob/lewd_clothing/*.dmi` (`gag_worn`, `kblindfold_pink`, `collar_red`, `kinkphones_pink_off`, `ballmittens`, `shackles_pink`, `latex_straight_jacket`) |
| `tie_body/groin/arms/legs` | `.../mob/lewd_clothing/lewd_uniform/lewd_uniform.dmi`, `lewd_gloves.dmi`, `lewd_shoes.dmi` (`shibari_body/groin/arms/legs_greyscale`) |

**Авторы:** участники WhiteMoon-Station, Skyrat-tg (Skyrat Station 13) и S.P.L.U.R.T. Station.
**Лицензия:** [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) (README WhiteMoon-Station: все ассеты,
включая иконки и звуки, под CC BY-SA 3.0, если не указано иное).
**Изменения:** состояния DMI разрезаны на полосы 128×32 (юг, север, восток, запад) и собраны в листы по строкам; цветовые слои
сведены в один, у пропущенных размеров взят ближайший меньший; иконка LustWish — первый кадр анимации. Изменённые файлы распространяются под той же лицензией CC BY-SA 3.0.

## Звуки и тексты взаимодействий

| Файлы STARFORGE | Исходник в WhiteMoon-Station |
| --- | --- |
| `Resources/Sounds/lewd_<имя>.ogg` (bang, bj, champ, champ_fingering, foot_dry/wet, kiss, oral, slap, squelch, hug, final_f/m, moan_f/m, girlmouth, guymouth) | `modular_zzplurt/sound/interactions/<имя>.ogg` (`girlmouth (1).ogg` → `lewd_girlmouth1`) |
| `Resources/Sounds/lewd_vibrate.ogg` | `modular_skyrat/modules/modular_items/lewd_items/sounds/vibrate.ogg` |
| `Resources/Data/lewd_interactions.json` (названия, описания, тексты, части тела, звуки, числа) | `modular_zzplurt/code/modules/lewd/interaction_menu/interactions/lewd/*.dm` |

Звуки — CC BY-SA 3.0, как графика. Тексты взаимодействий взяты из файлов кода `.dm`, а код WhiteMoon-Station распространяется под
**AGPL v3** (до 2014 — GPL v3): при публикации сборки с этим JSON исходники STARFORGE должны быть доступны на условиях AGPL, либо тексты нужно
переписать своими словами. Русские названия (`name_ru`) — перевод STARFORGE.
