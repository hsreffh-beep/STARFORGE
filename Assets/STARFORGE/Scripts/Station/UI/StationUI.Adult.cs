using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public partial class StationUI
    {
        static readonly string[] ConsentLabels = { "No", "Ask", "Yes" };
        static readonly string[] GenitalStyles = { "Нет", "Пенис", "Вульва", "Оба" };
        static readonly string[] AnatomySections = { "Гениталии", "Грудь", "Живот", "Ягодицы" };

        int anatomySection;

        int creatorPreviewMode;
        bool creatorPreviewChosen;
        const int AnatomyTab = 9;
        const int ConsentTab = 10;

        void CreatorAnatomy(CharacterProfile p, Rect b)
        {
            BeginCreatorPage(b, out float x, out float y, out float w);
            w = Mathf.Min(w, 600f);
            float tabWidth = w / AnatomySections.Length;
            for (int i = 0; i < AnatomySections.Length; i++)
                if (GUI.Button(new Rect(x + i * tabWidth, y, tabWidth - 4, 30), AnatomySections[i],
                    i == anatomySection ? theme.TabActive : theme.Tab))
                {
                    anatomySection = i;
                    previewDir = i == 3 ? 1 : i == 2 ? 2 : 0;
                    colorOpen = null;
                }
            y += 48f;

            switch (anatomySection)
            {
                case 0:
                    p.genitalStyle = CreatorSegments(x, ref y, w, "Тип", GenitalStyles, p.genitalStyle);
                    if (p.genitalStyle > 0)
                    {
                        p.genitalSize = AnatomySize(x, ref y, w, "Размер", p.genitalSize, 4);
                        y = CtToggle(x, y, w, "Отдельный цвет", ref p.customAnatomyColor);
                        if (p.customAnatomyColor)
                            p.anatomyColor = ColorRow("anatomy", x, ref y, w, "Цвет", CharacterProfile.SkinTones, p.anatomyColor);
                    }
                    break;
                case 1: p.chestSize = AnatomySize(x, ref y, w, "Размер груди", p.chestSize, 4); break;
                case 2: p.bellySize = AnatomySize(x, ref y, w, "Объём живота", p.bellySize, 4); break;
                case 3: p.hipsSize = AnatomySize(x, ref y, w, "Объём ягодиц", p.hipsSize, 4); break;
            }
            EndCreatorPage(y);
        }

        void CreatorConsent(CharacterProfile p, Rect b)
        {
            BeginCreatorPage(b, out float x, out float y, out float w);
            w = Mathf.Min(w, 600f);
            y = CtHeader(x, y, w, "Согласие", "");
            p.erpPreference = (LewdPreference)CreatorSegments(x, ref y, w, "ERP", ConsentLabels, (int)p.erpPreference);
            y = CtToggle(x, y, w, "Только текстовый отыгрыш", ref p.textOnlyLewd);
            if (!p.textOnlyLewd)
            {
                p.restraintPreference = (LewdPreference)CreatorSegments(x, ref y, w, "Связывание", ConsentLabels, (int)p.restraintPreference);
                p.nonConPreference = (LewdPreference)CreatorSegments(x, ref y, w, "Non-con", ConsentLabels, (int)p.nonConPreference);
                y = CtToggle(x, y, w, "Требовать защиту в интимной сцене", ref p.requireLewdBarrier);
                y += 10f;
                y = CtHeader(x, y, w, "Возбуждение", "");
                GUI.Label(new Rect(x, y + 4, 130, 24), "Порог", theme.Label);
                float tolerance = p.lewdTolerance > 0f ? p.lewdTolerance : 1f;
                p.lewdTolerance = Mathf.Round(theme.Slider(new Rect(x + 130, y + 4, w - 180, 20), tolerance, 0.5f, 2f) * 20f) / 20f;
                GUI.Label(new Rect(x + w - 46, y + 4, 46, 24), p.lewdTolerance.ToString("0.00") + "×", theme.Center);
                y += 34f;
            }
            Rect note = new Rect(x, y + 6, w, 68);
            string instructions = p.textOnlyLewd ? "Игровые приглашения и эффекты ERP отключены."
                : "Сцены, связывание и Non-con подтверждаются отдельно. /lewd stop останавливает сцену.";
            GUI.Label(note, instructions, new GUIStyle(theme.Label) { wordWrap = true });
            EndCreatorPage(y + 74);
        }

        int CreatorSegments(float x, ref float y, float w, string title, string[] labels, int selected)
        {
            selected = Mathf.Clamp(selected, 0, labels.Length - 1);
            GUI.Label(new Rect(x, y + 5, 108, 22), title, theme.Label);
            float width = Mathf.Max(1f, (w - 112) / labels.Length);
            for (int i = 0; i < labels.Length; i++)
                if (GUI.Button(new Rect(x + 112 + i * width, y, Mathf.Max(1f, width - 4), 28), labels[i], i == selected ? theme.TabActive : theme.Tab))
                    selected = i;
            y += 34;
            return selected;
        }

        int AnatomySize(float x, ref float y, float w, string title, int value, int max)
        {
            GUI.Label(new Rect(x, y + 4, 104, 24), title, theme.Label);
            value = Mathf.RoundToInt(theme.Slider(new Rect(x + 112, y + 4, Mathf.Max(1f, w - 162), 20), Mathf.Clamp(value, 0, max), 0, max));
            GUI.Label(new Rect(x + w - 42, y + 4, 42, 24), value + " / " + max, theme.Center);
            y += 32;
            return value;
        }

        void OpenLewdChoices(StationSim sim, CrewMember target)
        {
            var actions = new List<KeyValuePair<string, System.Action>>();
            foreach (StationSim.LewdAction action in System.Enum.GetValues(typeof(StationSim.LewdAction)))
            {
                var choice = action;
                actions.Add(new KeyValuePair<string, System.Action>(StationSim.LewdActionLabel(choice), () =>
                {
                    // Client sends the action itself. The host's normal IMGUI replay must not submit it again.
                    if (!game.ReplayingRemotePlayer)
                        SendEmote(sim, "/lewd request " + target.Id + " " + (int)choice);
                }));
            }
            OpenChoices(target.Cell, "ERP", actions);
        }
    }
}
