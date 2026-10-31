# Art and data credits: station

Источник: BlueMoon-Station.

- Resources/Stations/BoxStation/* — карта _maps/map_files/BoxStation/BoxStation.dmm и спрайты её объектов, сконвертированные
  Tools/import_station.py (сглаживание стен пересобрано по состояниям 1-i … 4-f, декали окрашены цветом из кода).
  Встроены шаблоны комнат: _maps/RandomRuins/StationRuins/Box/Engine/engine_sm.dmm (машинное отделение с суперматерией)
  и modular_bluemoon/_maps/RandomRuins/StationRuins/maint/box/cargo_shuttle_shuttters/good.dmm.
- Resources/Characters/* — части тел icons/mob/human_parts_greyscale.dmi (человек, ящер, мотылёк; ноги — слои front + behind),
  глаза human_face.dmi, причёски из sprite_accessories, аксессуары (уши, хвосты, морды, рога, гребни, крылья) из /datum/sprite_accessory,
  рабочая одежда по снаряжению профессий (icons/mob/clothing/*, modular_bluemoon/*), киборги icons/mob/robots.dmi, мехи icons/mecha/mecha.dmi.
- Resources/Items/* и Resources/Data/items.json — предметы из code/game/objects/items и modules (иконки icons/obj/*).
- Resources/Data/research.json — техвеб (узлы и чертежи) из code/modules/research.
- Resources/Data/jobs.json — профессии, слоты, доступы из code/modules/jobs/job_types (русские названия и перевод руководителей — STARFORGE).
- Resources/Data/quirks.json, accessories.json — особенности и части тел без контента 18+.
- Resources/Data/conversations.json, dialogue.json — оригинальные реплики STARFORGE (не из BlueMoon и не из Barotrauma).
- Resources/Characters/worn/* — надетая одежда (build_worn_icon: mob_overlay_icon или icons/mob/clothing/<слот>.dmi).
- Resources/Sounds/* — звуки BlueMoon из sound/weapons, sound/effects, sound/voice, sound/machines, sound/surgery (список в Tools/import_sounds.py).
- Лицензия BlueMoon: код AGPL v3, иконки и звуки CC BY-SA 3.0. Контент 18+ не конвертировался.
