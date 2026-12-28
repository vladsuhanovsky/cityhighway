using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;
using Entry = CityHighways.Presentation.SocialReportOutbox.Entry;

namespace CityHighways.Presentation
{
    internal sealed class ReportQueueView : VisualElement
    {
        internal sealed class Snapshot
        {
            internal bool SignedIn, Available, Blocked, Busy;
            internal long DiskRetry;
            internal readonly List<Item> Items = new List<Item>();
        }

        // Read only display metadata. No ticket, raw ID, replay or user-provided
        // map title is copied into the view, even for an old outbox.
        [Serializable]
        sealed class Header
        {
            public string action = "", mode = "", mapPath = "";
            public int score = 0;
        }

        // Social refreshes rebuild the page. A report can contain a large
        // replay, so parse each immutable payload once for the entry's lifetime.
        static readonly ConditionalWeakTable<Entry, Header> Headers = new ConditionalWeakTable<Entry, Header>();

        static Header ReadHeader(Entry entry)
        {
            try { return JsonUtility.FromJson<Header>(entry.requestJson) ?? new Header(); }
            catch (ArgumentException) { return new Header(); }
        }

        internal sealed class Item
        {
            internal long Created, Due;
            internal ReportIssue Issue;
            internal string Token = Guid.NewGuid().ToString("N");
            internal int Attempts, Score;
            internal bool Sending, Accepted;
            internal string Mode, Map;
            internal bool Retry => !Accepted && Attempts > 0;
            internal bool Review => Retry && !Sending && ReportDelivery.NeedsAttention(Issue);
        }

        internal static Snapshot Capture(SocialReportOutbox queue, string owner, bool available,
            Entry flight = null, Entry accepted = null, long diskRetry = 0)
        {
            if (!SocialReportOutbox.ValidOwner(owner)) return new Snapshot();
            var view = new Snapshot
            {
                SignedIn = true, Available = available, Blocked = queue.LoadBlocked, DiskRetry = diskRetry,
                Busy = flight != null || accepted != null
            };
            foreach (var e in queue.Entries.Where(x => x.ownerSteamId == owner).OrderBy(x => x.createdUtcTicks))
            {
                var item = new Item
                {
                    Created = e.createdUtcTicks, Due = e.nextAttemptUtcTicks, Attempts = e.attempts,
                    Accepted = e == accepted, Sending = e == flight, Issue = e.Issue, Token = e.Token
                };
                var header = Headers.GetValue(e, ReadHeader);
                if (header.action == "report" &&
                    (header.mode == "classic" || header.mode == "coop" || header.mode == "magnate"))
                {
                    item.Mode = header.mode;
                    item.Score = header.score;
                    if (item.Mode != "magnate")
                        item.Map = GameSetup.Maps.FirstOrDefault(map => map.Path == header.mapPath)?.DisplayTitle;
                }
                view.Items.Add(item);
            }
            return view;
        }

        static string Delay(long ticks)
        {
            long seconds = (long)Math.Ceiling(ticks / (double)TimeSpan.TicksPerSecond);
            return seconds >= 3600 ? T($"{seconds / 3600} h {(seconds / 60) % 60} min",
                $"{seconds / 3600} ч {(seconds / 60) % 60} мин") : $"{seconds / 60}:{seconds % 60:00}";
        }

        internal static string State(Snapshot view, Item item, long now)
        {
            if (item.Accepted)
                return T("Received · Saving confirmation locally", "Принято · Сохраняем подтверждение на диске");
            if (item.Sending) return T("Sending…", "Отправляем…");
            if (view.DiskRetry > now) return T("Waiting for disk access", "Ждём доступа к диску");
            if (!view.Available) return T("Waiting for connection", "Ожидает подключения");
            if (item.Due <= now) return T("Queued", "В очереди");
            string reason = ReportDelivery.Title(item.Issue);
            return (reason.Length == 0 ? "" : reason + " · ") +
                T("Retry in ", "Повтор через ") + Delay(item.Due - now);
        }

        internal sealed class Navigation
        {
            internal bool Retries, Review;
            internal string Expanded;
            internal int Page;
        }

        const int PerPage = 4;
        readonly Snapshot _view;
        readonly Navigation _nav;
        readonly Func<long> _clock;
        readonly VisualElement _list = Ui.Column();
        readonly VisualElement _pages = Ui.Row();
        readonly List<Action<long>> _timers = new List<Action<long>>();
        readonly Button _all, _retry, _review;
        readonly Func<Item, bool> _retryNow;

        internal ReportQueueView(Snapshot view, Navigation nav, Action openLocal, Func<long> clock = null,
            Func<Item, bool> retryNow = null)
        {
            _view = view;
            _nav = nav;
            _retryNow = retryNow;
            _clock = clock ?? (() => DateTime.UtcNow.Ticks);
            name = "report-queue";
            style.flexShrink = 0;
            if (!view.SignedIn || view.Blocked || view.Items.Count == 0)
            {
                nav.Expanded = null;
                nav.Page = 0;
                nav.Retries = nav.Review = false;
                string title = !view.SignedIn ? T("Steam is offline", "Нет подключения к Steam")
                    : view.Blocked ? T("Queue unavailable", "Очередь недоступна")
                    : T("Queue empty", "Очередь пуста");
                string hint = !view.SignedIn
                    ? T("Sign in to Steam to see your pending results. Local records are still available.",
                        "Войдите в Steam, чтобы увидеть свои отчёты. Локальные рекорды доступны без подключения.")
                    : view.Blocked
                        ? T("Could not read the queue. Files preserved. Check disk access and restart the game.",
                            "Не удалось прочитать очередь. Файлы сохранены. Проверьте доступ к диску и перезапустите игру.")
                        : T("There are no pending results for this account.", "У этого аккаунта нет результатов, ожидающих отправки.");
                Add(SocialDirectory.Notice("reports-notice", title, hint,
                    LocalizationService.Get("menu.clubs.open_local"), () => { if (panel != null) openLocal(); }));
                return;
            }

            var intro = MenuSkin.Card(12);
            intro.style.marginBottom = 8;
            intro.Add(Line(T("Match results", "Результаты партий"), Theme.Gold, 18, true));
            intro.Add(Line(view.Available
                ? T("Results are sent automatically. Earlier weeks do not count towards this week's club goal.",
                    "Результаты отправляются автоматически. Партии прошлых недель не идут в текущую цель клуба.")
                : T("Results are saved on this device. Uploads resume automatically when the profile reconnects.",
                    "Результаты сохранены на устройстве. После подключения профиля отправка продолжится автоматически."),
                Theme.Text, 15));
            Add(intro);
            var filters = Ui.Row();
            filters.style.marginBottom = 8;
            int retries = view.Items.Count(x => x.Retry);
            _all = Control("all", T("All", "Все") + " · " + view.Items.Count, () => Filter(false));
            _retry = Control("retry", T("Retries", "Повторная отправка") + " · " + retries, () => Filter(true));
            int checks = view.Items.Count(x => x.Review);
            _review = Control("review", T("Needs attention", "Проверить") + " · " + checks, () => Filter(false, true));
            if (checks == 0) nav.Review = false;
            Ui.SetEnabled(_review, checks > 0);
            if (retries == 0) nav.Retries = false;
            Ui.SetEnabled(_retry, retries > 0);
            filters.Add(_all);
            filters.Add(_retry);
            filters.Add(_review);
            Add(filters);
            Add(_list);
            Add(_pages);
            Render();
            schedule.Execute(() =>
            {
                long now = _clock();
                foreach (var update in _timers) update(now);
            }).Every(1000);
        }

        static Label Line(string value, Color color, int size, bool bold = false)
        {
            var label = Ui.Text(value, size, color, bold);
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.minWidth = 0;
            label.style.flexShrink = 1;
            return label;
        }

        Button Control(string key, string caption, Action run)
        {
            var button = MenuSkin.Button(caption, null, ButtonKind.Secondary, 15);
            button.name = "gamepad-reports-" + key;
            button.clicked += () => { if (panel != null && Contains(button) && button.enabledInHierarchy) run(); };
            button.style.flexBasis = 0;
            button.style.flexGrow = 1;
            button.style.minHeight = 38;
            button.style.whiteSpace = WhiteSpace.Normal;
            button.style.marginRight = 5;
            return button;
        }

        void Filter(bool retry, bool review = false)
        {
            _nav.Expanded = null;
            _nav.Review = review;
            _nav.Retries = retry;
            _nav.Page = 0;
            Render();
        }

        void Render()
        {
            MenuSkin.SelectTab(_all, !_nav.Retries && !_nav.Review);
            MenuSkin.SelectTab(_review, _nav.Review);
            MenuSkin.SelectTab(_retry, _nav.Retries);
            _timers.Clear();
            _list.Clear();
            _pages.Clear();
            var items = _view.Items.Where(x => _nav.Review ? x.Review : !_nav.Retries || x.Retry).ToList();
            int selected = items.FindIndex(x => x.Token == _nav.Expanded);
            if (selected < 0) _nav.Expanded = null;
            else _nav.Page = selected / PerPage;
            int last = (items.Count - 1) / PerPage;
            _nav.Page = Mathf.Clamp(_nav.Page, 0, last);
            foreach (var item in items.Skip(_nav.Page * PerPage).Take(PerPage)) AddItem(item);
            if (last == 0) return;
            void Move(int step)
            {
                _nav.Expanded = null;
                _nav.Page += step;
                Render();
                bool forward = _nav.Page == 0 || (step > 0 && _nav.Page < last);
                _pages.Q<Button>(forward ? "gamepad-reports-next" : "gamepad-reports-prev").Focus();
            }
            var prev = Control("prev", T("Previous", "Назад"), () => Move(-1));
            var next = Control("next", T("Next", "Далее"), () => Move(1));
            Ui.SetEnabled(prev, _nav.Page > 0);
            Ui.SetEnabled(next, _nav.Page < last);
            _pages.Add(prev);
            var counter = Line($"{_nav.Page + 1} / {last + 1}", Theme.Text, 15, true);
            counter.style.marginLeft = 10;
            counter.style.marginRight = 15;
            counter.style.alignSelf = Align.Center;
            _pages.Add(counter);
            _pages.Add(next);
        }

        void AddItem(Item item)
        {
            var card = MenuSkin.Card(10);
            card.name = "report-entry";
            card.style.flexShrink = 0;
            card.style.marginBottom = 6;
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            card.Add(row);
            var accent = item.Accepted ? GameColors.Success : item.Retry && !item.Sending ? Theme.Gold : Theme.Text;
            var glyph = item.Mode == "classic" ? MenuIcon.Glyph.Trophy : item.Mode == "coop"
                ? MenuIcon.Glyph.Flag : item.Mode == "magnate" ? MenuIcon.Glyph.Road : MenuIcon.Glyph.Document;
            var icon = new MenuIcon(glyph, 26, accent);
            icon.style.marginRight = 12;
            row.Add(icon);
            var summary = Ui.Column();
            summary.style.flexGrow = 1;
            summary.style.flexBasis = 0;
            summary.style.minWidth = 0;
            string mode = item.Mode == "classic" ? T("Competition", "Соревнование") : item.Mode == "coop"
                ? T("Co-op", "Кооператив") : item.Mode == "magnate" ? T("Logistics Tycoon", "Логистический магнат")
                : T("Saved report", "Сохранённый отчёт");
            summary.Add(Line(mode + (item.Map == null ? "" : " · " + item.Map), Theme.Text, 16, true));
            string date = new DateTime(item.Created, DateTimeKind.Utc).ToString("dd.MM.yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture);
            string score = item.Mode == null ? "" : " · " + T("Score ", "Очки ") + item.Score;
            var details = Line("", MenuSkin.Muted, 14);
            summary.Add(details);
            row.Add(summary);
            var status = Line("", accent, 15, true);
            status.style.flexBasis = Length.Percent(34);
            status.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(status);
            bool expanded = _nav.Expanded == item.Token;
            var toggle = Control("details-" + item.Token,
                expanded ? T("Close", "Свернуть") : T("Details", "Детали"), () =>
                {
                    _nav.Expanded = expanded ? null : item.Token;
                    Render();
                    var selected = _list.Q<Button>("gamepad-reports-details-" + item.Token);
                    if (selected == null) return;
                    selected.Focus();
                    selected.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(selected.parent.parent);
                });
            toggle.style.flexBasis = 98;
            toggle.style.flexGrow = toggle.style.flexShrink = 0;
            toggle.style.marginLeft = 10;
            toggle.style.marginRight = 0;
            row.Add(toggle);
            Action<long> updateDetails = expanded ? Details(card, item) : null;
            void Update(long now)
            {
                string earlier = SocialReportOutbox.SameUtcWeek(item.Created, now)
                    ? "" : T(" · Earlier week", " · До начала недели");
                details.text = date + score + earlier;
                status.text = State(_view, item, now);
                updateDetails?.Invoke(now);
            }
            Update(_clock());
            _timers.Add(Update);
            _list.Add(card);
        }

        Action<long> Details(VisualElement card, Item item)
        {
            card.style.borderLeftWidth = 4;
            card.style.borderLeftColor = Theme.Gold;
            var panel = MenuSkin.Card(10);
            panel.name = "report-details";
            panel.style.marginTop = 8;
            panel.style.backgroundColor = MenuSkin.Inset;
            var history = Line("", Theme.Text, 14, true);
            var advice = Line("", Theme.Text, 15);
            advice.name = "report-advice";
            advice.style.marginTop = 5;
            var credit = Line("", MenuSkin.Muted, 14);
            credit.style.marginTop = 5;
            panel.Add(history);
            panel.Add(advice);
            panel.Add(credit);
            card.Add(panel);

            bool submitted = false;
            bool Offer(long now) => !submitted && _retryNow != null && !_view.Busy && _view.Available &&
                _view.DiskRetry <= now && !item.Sending && !item.Accepted &&
                ReportDelivery.CanExpedite(item.Issue, item.Attempts, item.Due, now);
            Button send = null;
            send = Control("send-" + item.Token, T("Send now", "Отправить сейчас"), () =>
            {
                if (_nav.Expanded != item.Token || !Offer(_clock())) return;
                submitted = true;
                Ui.SetEnabled(send, false);
                // A successful submission can synchronously replace this view.
                if (!_retryNow(item))
                    advice.text = T("The queue changed. Reopen Uploads.", "Очередь изменилась. Откройте «Отправку» заново.");
            });
            send.style.flexGrow = 0;
            send.style.flexBasis = 38;
            send.style.marginTop = 8;
            send.style.marginRight = 0;
            panel.Add(send);

            string scheduled = new DateTime(item.Due, DateTimeKind.Utc)
                .ToString("dd.MM HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);
            return now =>
            {
                string reason = ReportDelivery.Title(item.Issue);
                string next = !_view.Available || _view.DiskRetry > now || item.Sending || now >= item.Due
                    ? reason : T("Next attempt · ", "Следующая попытка · ") + scheduled;
                history.text = item.Accepted ? T("Server confirmation received", "Сервер подтвердил приём") :
                    T($"Failed attempts · {item.Attempts}", $"Неудачных попыток · {item.Attempts}") +
                    (next.Length == 0 ? "" : "     " + next);
                if (!submitted) advice.text = ReportDelivery.Advice(_view, item, now);
                bool earlier = !SocialReportOutbox.SameUtcWeek(item.Created, now);
                credit.text = item.Mode == "magnate"
                    ? T("This match will not count toward the current club goal.",
                        "Партия не учитывается в текущей цели клуба.")
                    : T("This result can still improve your personal best, but will not count toward this week’s club goal.",
                        "Результат может улучшить личный рекорд. В текущую цель клуба он не войдёт.");
                Ui.Show(credit, earlier && !item.Accepted && item.Mode != null);
                Ui.Show(send, Offer(now));
            };
        }
    }
}
