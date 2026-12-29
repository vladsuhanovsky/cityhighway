using System;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // Only shown to a guest who can recover the current seat. Closing this
    // dialog or pressing Back must never disconnect the client.
    internal sealed class OnlineGuestExit : VisualElement
    {
        internal readonly Button Stay;

        internal OnlineGuestExit(int seat, bool pending, Func<bool> current, Func<bool> stepAway,
            Action leave, Action cancel)
        {
            name = "online-guest-exit";
            style.width = 490;
            style.maxWidth = Length.Percent(96);
            MenuSkin.Panel(this);
            Ui.Padding(this, 16, 18);

            var heading = Ui.Text(T($"Leave the match · Seat {seat + 1}", $"Выход из партии · Место {seat + 1}"),
                20, Theme.Gold, true);
            heading.style.whiteSpace = WhiteSpace.Normal;
            Add(heading);
            var note = Ui.Text(T(
                "A bot will take your seat. To come back while the host is playing, keep a return card in Online play.",
                "За вас продолжит бот. При выходе с возвратом карточка появится в разделе «Сетевая игра». Вернитесь, пока ведущий играет."),
                15, Theme.Text);
            note.style.marginTop = 8;
            note.style.whiteSpace = WhiteSpace.Normal;
            Add(note);
            var warning = Ui.Text(T("Your last move is still pending. It won’t be sent again.",
                "Последний ход ещё не подтверждён. Повторно его не отправим."), 14, Theme.Gold);
            warning.name = "online-guest-exit-warning";
            warning.style.whiteSpace = WhiteSpace.Normal;
            warning.style.marginTop = 6;
            Add(warning);
            Ui.Show(warning, pending);

            bool used = false;
            bool Active() => !used && panel != null && enabledInHierarchy && current();
            void Once(Action action)
            {
                if (!Active()) return;
                used = true;
                action();
            }
            Button Choice(string id, string text, ButtonKind kind, Action action)
            {
                var button = MenuSkin.Button(text, action, kind, 16);
                button.name = "gamepad-guest-" + id;
                button.style.marginTop = 8;
                button.style.minHeight = 38;
                button.style.whiteSpace = WhiteSpace.Normal;
                Add(button);
                return button;
            }
            Stay = Choice("stay", T("Stay in match", "Остаться в партии"), ButtonKind.Secondary, () => Once(cancel));
            Ui.MarkBack(Stay, () => Once(cancel));
            RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != UnityEngine.KeyCode.Escape || !Active()) return;
                evt.StopPropagation();
                Once(cancel);
            });
            Button keep = null;
            keep = Choice("step-away", T("Leave and rejoin", "Выйти с возвратом"), ButtonKind.Primary, () =>
            {
                if (!Active()) return;
                used = true;
                if (stepAway()) return;
                // The profile, account or match can change under an open dialog.
                used = false;
                keep.SetEnabled(false);
                warning.text = T("Can’t keep this seat. Check the active profile and connection.",
                    "Не удалось сохранить место. Проверьте профиль и подключение.");
                Ui.Show(warning, true);
                Stay.Focus();
            });
            Choice("leave", T("Leave without a return card", "Выйти без возврата"), ButtonKind.Ghost, () => Once(leave));
        }
    }
}
