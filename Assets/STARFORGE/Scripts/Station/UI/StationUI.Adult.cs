using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public partial class StationUI
    {
        static readonly string[] ConsentLabels = { "No", "Ask", "Yes" };
        static readonly string[] GenitalStyles = { "Нет", "Пенис", "Вульва", "Оба" };

        int creatorPreviewMode;
        bool creatorPreviewChosen;
        const int AnatomyTab = 9;
        const int ConsentTab = 10;

        void CreatorAnatomy(CharacterProfile p, Rect b)
        {
            BeginCreatorPage(b, out float x, out float y, out float w);
            y = CtHeader(x, y, w, "Гениталии", "");
            p.genitalStyle = CreatorSegments(x, ref y, w, "Тип", GenitalStyles, p.genitalStyle);
            if (p.genitalStyle > 0)
            {
                p.genitalSize = AnatomySize(x, ref y, w, "Размер", p.genitalSize, 4);
                y = CtToggle(x, y, w, "Задать цвет гениталий отдельно", ref p.customAnatomyColor);
                if (p.customAnatomyColor) p.anatomyColor = ColorRow("anatomy", x, ref y, w, "Цвет", CharacterProfile.SkinTones, p.anatomyColor);
            }
            y = CtHeader(x, y, w, "Форма тела", "");
            p.chestSize = AnatomySize(x, ref y, w, "Грудь", p.chestSize, 4);
            p.bellySize = AnatomySize(x, ref y, w, "Живот", p.bellySize, 4);
            p.hipsSize = AnatomySize(x, ref y, w, "Ягодицы", p.hipsSize, 4);
            EndCreatorPage(y);
        }

        void CreatorConsent(CharacterProfile p, Rect b)
        {
            BeginCreatorPage(b, out float x, out float y, out float w);
            y = CtHeader(x, y, w, "Предпочтения ERP", "Для взрослых персонажей");
            p.erpPreference = (LewdPreference)CreatorSegments(x, ref y, w, "ERP", ConsentLabels, (int)p.erpPreference);
            p.restraintPreference = (LewdPreference)CreatorSegments(x, ref y, w, "Связывание", ConsentLabels, (int)p.restraintPreference);
            p.nonConPreference = (LewdPreference)CreatorSegments(x, ref y, w, "Non-con", ConsentLabels, (int)p.nonConPreference);
            y = CtToggle(x, y, w, "Требовать защиту в интимной сцене", ref p.requireLewdBarrier);
            Rect note = new Rect(x, y + 6, w, 79);
            GUI.Label(note, "No — запретить. Ask — подтверждать приглашения. Yes — разрешить простые жесты при взаимном Yes. Сцены, связывание и Non-con всегда подтверждаются отдельно. /lewd stop завершает сцену.", new GUIStyle(theme.Label) { wordWrap = true });
            EndCreatorPage(y + 86);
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
