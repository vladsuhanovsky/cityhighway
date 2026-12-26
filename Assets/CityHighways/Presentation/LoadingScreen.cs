using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Mode-specific pixel scene with progress based on completed loading steps.</summary>
    public sealed class LoadingScreen
    {
        public VisualElement Root { get; }
        internal GameMode Mode { get; }
        static bool English => LocalizationService.Language == "en";
        readonly Label _subtitle, _stage, _tip, _percent;
        readonly VisualElement _track, _card;
        readonly string[] _tips;
        readonly string _failText;
        readonly Color _fill;
        int _tipIndex;
        Action _returnToMenu;

        public static readonly string[] MagnateTips =
        {
            "Скоропорт приносит много очков, но за каждый лишний раунд в пути теряет по 2.",
            "Тяжеловес едет только по широким дорогам: бетон, мосты и магистрали.",
            "Опасный груз в Центре требует взятки влиянием — иначе его конфискуют.",
            "Если на дорогу за раунд заехало больше фур, чем она пропускает, — пробка: все стоят и теряют очки.",
            "Своя дорога — бесплатный проезд для ваших фур и плата с чужих.",
            "Своя дорога, кликнутая ещё раз, становится магистралью: больше фур и тяжеловесы.",
            "Маршруты планируются тайно, а фуры едут разом — угадайте, где соберётся пробка.",
            "Первый раунд — раунд стройки: посмотрите, где лежат грузы, и проложите дорогу к ним.",
            "Хабом владеет тот, кто вложил в него больше очков стройки, — хаб можно перехватить.",
            "Отстающие ходят и грузятся первыми, а компания с наименьшим счётом получает +1 очко стройки.",
            "По своей дороге длиной от 2 участков фура едет на участок быстрее.",
            "Если груз увёл соперник, фура сама возьмёт другой с того же хаба.",
            "Второй, кто выполнит заказ мэрии, получает половину награды.",
            "Пустая фура ездит по любым дорогам — её можно заранее отправить к тяжеловесу.",
            "Тупики и единственные переправы строят только игроки — это ценные участки.",
        };

        static readonly string[] MagnateTipsEnglish =
        {
            "Perishable cargo scores highly, but loses 2 points for every extra round in transit.",
            "Heavy cargo can only use wide roads: concrete roads, bridges and highways.",
            "Hazardous cargo in the Centre requires an influence bribe or it will be confiscated.",
            "When too many trucks enter a road in one round, they all get stuck and lose points.",
            "Your roads are free for your trucks and generate tolls from rivals.",
            "Upgrade your road to a highway for more capacity and heavy cargo access.",
            "Plan routes secretly; trucks move together. Predict where traffic jams will form.",
            "The opening round is for construction: inspect cargo locations and build toward them.",
            "The company investing the most construction points owns the hub, which can change hands.",
            "Trailing companies act and load first; the lowest-scoring company gets 1 extra construction point.",
            "Your trucks travel faster on your own roads that are two or more segments long.",
            "If a rival takes a shipment, your truck tries another shipment at the same hub.",
            "The second company to finish a city order earns half the reward.",
            "Empty trucks can use any road, including narrow roads, to reach heavy cargo.",
            "Dead ends and sole river crossings are valuable roads only players can build.",
        };

        public static readonly string[] CompetitionTips =
        {
            "Длинные дороги приносят больше очков: дорога из 6 участков выгоднее трёх по 2.",
            "Цвет дороги — её ресурс. Белую дорогу можно построить картами любого одного цвета.",
            "Техника заменяет любую карту, но открытую технику можно взять только первой картой — и это весь ход.",
            "Невыполненный контракт в конце партии отнимает очки — не набирайте лишних.",
            "Контракт засчитается и через чужие дороги, если на пути есть хотя бы одна ваша, — но владельцу придётся заплатить.",
            "Соперники платят вам за проезд по вашим дорогам — стройте там, где все захотят ехать.",
            "Свою дорогу можно улучшить до магистрали: больше очков и дороже проезд для соперников.",
            "Загруженная дорога встаёт в пробку — объезд может оказаться выгоднее.",
            "Сделка не тратит ход: раз в ход предложите сопернику обмен картами.",
            "Пропуск, проданный в сделке, позволяет сопернику до конца партии ездить по вашим дорогам бесплатно.",
            "Влияние в очки не превращается — тратьте его во время партии.",
            "Цель мэрии достаётся только первому, кто её выполнит.",
            "Когда у кого-то остаётся мало участков дороги, начинается последний круг — следите за счётчиком.",
            "Взятка в последнем круге — риск: перед итогами нераскрытые взятки могут всплыть.",
            "Карта удачи может принести и баф, и дебаф — под кнопкой «Удача» видно, что осталось в колоде.",
        };

        static readonly string[] CompetitionTipsEnglish =
        {
            "Long roads score more than several short ones of the same total length.",
            "A road's colour shows its resource. White roads accept any single resource type.",
            "Machinery substitutes for any resource, but taking face-up machinery ends your turn.",
            "Unfinished contracts cost points at game end. Do not keep too many.",
            "A contract can use rival roads if it includes your own, but you pay their owners.",
            "Rivals pay tolls when they travel your roads. Build busy connections.",
            "Upgrade your roads to highways for more points and higher tolls.",
            "Traffic jams make detours worthwhile.",
            "Trading cards once per turn does not consume your action.",
            "A sold pass lets the buyer travel your roads for free until game end.",
            "Influence does not convert into points. Spend it during the game.",
            "Only the first player to achieve a City Hall goal receives its reward.",
            "The final round begins when someone runs low on road pieces.",
            "Bribes made near game end may be discovered in the final audit.",
            "Luck cards can help or hurt; check how many remain in the deck.",
        };

        public static readonly string[] CooperativeTips =
        {
            "Все компании — одна команда, противник — сам город. Побеждаете или проигрываете вместе.",
            "Сеть общая: дорога любого союзника засчитывается в ваши заказы, и проезд по ней бесплатный.",
            "Кризис растёт сам каждые несколько кругов, а ремонт, снегопад и парад добавляют ещё.",
            "Если кризис дойдёт до предела — команда проиграла. Не тяните с заказами.",
            "Сделки помогают делиться картами: отдайте союзнику ресурс, которого ему не хватает.",
            "Взяток, аукциона и пропусков в кооперативе нет — только общая стройка.",
            "Договоритесь, кто какой район тянет, чтобы не строить две дороги в одно место.",
            "Длинная общая магистраль закрывает сразу несколько заказов.",
            "Чем больше игроков, тем больше заказов нужно выполнить для победы.",
            "Когда у кого-то кончаются участки, начинается последний круг — заказов к этому времени должно хватить.",
        };

        static readonly string[] CooperativeTipsEnglish =
        {
            "All companies form one team against the city. You win or lose together.",
            "Roads are shared: each ally's roads count for city orders and carry no tolls.",
            "Crisis rises over time, with repairs, snow and parades adding more.",
            "If crisis reaches the limit, everyone loses. Finish orders early.",
            "Trade the resources your teammates need.",
            "Co-op has no bribes, auctions or passes: work together on construction.",
            "Coordinate which districts you connect so you do not duplicate routes.",
            "A long shared highway can complete multiple city orders.",
            "More players means more orders are needed for victory.",
            "When anyone runs out of road pieces, the final round starts; finish enough orders first.",
        };

        public static LoadingScreen Magnate() =>
            new LoadingScreen(LocalizationService.Language == "en" ? "Logistics Magnate" : "Логистический магнат",
                LocalizationService.Language == "en" ? "Generating a new city" : "Генерируем новый город",
                LocalizationService.Language == "en" ? MagnateTipsEnglish : MagnateTips,
                GameMode.Magnate, new Color32(255, 192, 65, 255), LocalizationService.Language == "en" ? "Could not generate the city: " : "Не удалось построить город: ");

        public static string CompetitionTitle(string title, bool english)
        {
            if (!english) return title;
            if (title == "Обучение") return "Training";
            if (title == "Соревнование") return "Competitive";
            if (title == "Рейд на рекорд") return "Record raid";
            return title;
        }

        public static LoadingScreen Competition(string title = "Соревнование") =>
            new LoadingScreen(CompetitionTitle(title, LocalizationService.Language == "en"),
                LocalizationService.Language == "en" ? "Preparing the game" : "Готовим партию",
                LocalizationService.Language == "en" ? CompetitionTipsEnglish : CompetitionTips,
                GameMode.Classic, new Color32(255, 112, 121, 255), LocalizationService.Language == "en" ? "Could not start the game: " : "Не удалось начать партию: ");

        public static LoadingScreen Cooperative() =>
            new LoadingScreen(LocalizationService.Language == "en" ? "Cooperative" : "Кооператив",
                LocalizationService.Language == "en" ? "Assembling your team" : "Собираем команду против города",
                LocalizationService.Language == "en" ? CooperativeTipsEnglish : CooperativeTips,
                GameMode.Coop, new Color32(78, 233, 216, 255), LocalizationService.Language == "en" ? "Could not start the game: " : "Не удалось начать партию: ");

        // Preserve the constructor used by external callers of the old illustrated screen.
        public LoadingScreen(string title, string subtitle, string[] tips, string artPath, Color accent, string failText)
            : this(title, subtitle, tips, artPath == GeneratedArt.CooperativeLoading ? GameMode.Coop :
                artPath == GeneratedArt.CompetitionLoading ? GameMode.Classic : GameMode.Magnate, accent, failText) { }

        LoadingScreen(string title, string subtitle, string[] tips, GameMode mode, Color accent, string failText)
        {
            Mode = mode;
            _tips = tips != null && tips.Length > 0 ? tips : MagnateTips;
            _failText = failText ?? (English ? "Error: " : "Ошибка: ");
            Root = new VisualElement { name = "game-loading", pickingMode = PickingMode.Position };
            Ui.Fill(Root);
            Root.style.backgroundColor = (Color)new Color32(9, 20, 40, 255);
            Root.style.alignItems = Align.Center;
            Root.style.overflow = Overflow.Hidden;
            Root.Add(new LoadingCityScene(mode));

            var header = Ui.Column();
            header.style.height = Length.Percent(32);
            header.style.width = Length.Percent(96);
            header.style.justifyContent = Justify.Center;
            header.style.alignItems = Align.Center;
            var line = Ui.Row();
            line.style.justifyContent = Justify.Center;
            line.style.width = Length.Percent(100);
            var icon = new MenuIcon(ModeTabs.Glyph(mode), 32, accent);
            icon.style.marginRight = 12;
            line.Add(icon);
            var heading = Caption("loading-title", title, 36, Color.white, true);
            heading.style.unityTextAlign = TextAnchor.MiddleCenter;
            line.Add(heading);
            header.Add(line);
            _subtitle = Caption("loading-subtitle", subtitle, 18, accent, true);
            _subtitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            _subtitle.style.marginTop = 4;
            header.Add(_subtitle);
            Root.Add(header);

            var footer = Ui.Column();
            footer.style.position = Position.Absolute;
            footer.style.bottom = 0;
            footer.style.height = Length.Percent(31);
            footer.style.width = Length.Percent(92);
            footer.style.justifyContent = Justify.Center;
            Root.Add(footer);
            _card = MenuSkin.Card(16);
            _card.name = "loading-card";
            _card.style.borderTopColor = accent;
            _card.style.borderTopWidth = 3;
            footer.Add(_card);
            var row = Ui.Row();
            _stage = Caption("loading-stage", "", 17, Color.white, true);
            _stage.style.flexGrow = 1;
            _stage.style.minWidth = 0;
            row.Add(_stage);
            _percent = Caption("loading-percent", "", 18, accent, true);
            _percent.style.flexShrink = 0;
            _percent.style.marginLeft = 12;
            row.Add(_percent);
            _card.Add(row);
            _track = Ui.Row();
            _track.name = "loading-progress";
            _track.style.marginTop = 9;
            _track.style.marginBottom = 10;
            _card.Add(_track);
            _fill = accent;
            for (int i = 0; i < 32; i++)
            {
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.style.flexGrow = 1;
                cell.style.height = 10;
                if (i > 0) cell.style.marginLeft = 3;
                _track.Add(cell);
            }
            var advice = Ui.Row();
            var badge = Caption("loading-badge", English ? "TIP" : "СОВЕТ", 13, accent, true);
            badge.style.flexShrink = 0;
            badge.style.marginRight = 12;
            advice.Add(badge);
            _tipIndex = (Environment.TickCount & int.MaxValue) % _tips.Length;
            _tip = Caption("loading-tip", _tips[_tipIndex], 15, new Color32(205, 223, 244, 255), false);
            _tip.style.minWidth = 0;
            advice.Add(_tip);
            _card.Add(advice);
            SetProgress(0, 1, English ? "Preparing…" : "Подготовка…");
            Root.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float scale = Mathf.Clamp(Mathf.Min(evt.newRect.height / 800, evt.newRect.width / 1250), .83f, 1.4f);
                bool compact = evt.newRect.height < 625;
                footer.style.maxWidth = 920 * scale;
                heading.style.fontSize = Mathf.Round(36 * scale);
                icon.style.width = icon.style.height = Mathf.Round(32 * scale);
                _subtitle.style.fontSize = Mathf.Round(19 * scale);
                _tip.style.fontSize = Mathf.Round(16 * scale);
                badge.style.fontSize = Mathf.Round(14 * scale);
                _stage.style.fontSize = _percent.style.fontSize = Mathf.Round(18 * scale);
                Ui.Padding(_card, compact ? 8 : 16, compact ? 12 : 20);
                _track.style.marginTop = _track.style.marginBottom = compact ? 5 : 10;
            });
            if (_tips.Length > 1) _tip.schedule.Execute(NextTip).StartingIn(5000).Every(5000);
        }

        static Label Caption(string name, string text, float size, Color color, bool bold)
        {
            var label = Ui.Text("", size, color, bold);
            label.name = name;
            label.enableRichText = false;
            label.text = text;
            return label;
        }

        internal void NextTip()
        {
            _tipIndex = (_tipIndex + 1) % _tips.Length;
            _tip.text = _tips[_tipIndex];
        }

        public void SetCity(string name)
        {
            if (!string.IsNullOrEmpty(name))
                _subtitle.text = English ? $"City: {MagnateLocationText.Name(name)}" : $"Город «{name}»";
        }

        public void SetSubtitle(string text)
        {
            if (!string.IsNullOrEmpty(text)) _subtitle.text = text;
        }

        internal void SetProgress(int completed, int total, string stage)
        {
            float ratio = total > 0 ? Mathf.Clamp01((float)completed / total) : 1f;
            _stage.text = stage;
            _percent.text = Mathf.FloorToInt(ratio * 100) + "%";
            int filled = Mathf.FloorToInt(ratio * _track.childCount);
            for (int i = 0; i < _track.childCount; i++)
                _track[i].style.backgroundColor = i < filled ? _fill : (Color)new Color32(48, 73, 99, 255);
        }

        public void Run(CityHighwaysApp app, IList<(string label, Action action)> steps, Action done, Action onError)
        {
            int index = 0;
            void Next()
            {
                if (index >= steps.Count)
                {
                    SetProgress(index, steps.Count, English ? "Ready!" : "Готово!");
                    app.Tweener.After(0.25f, done);
                    return;
                }
                var step = steps[index];
                SetProgress(index, steps.Count, step.label);
                // Allow a repaint with the stage label before doing the expensive work.
                app.Tweener.After(0.06f, () =>
                {
                    try { step.action(); }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                        ShowFailure(_failText + e.Message, onError);
                        return;
                    }
                    index++;
                    Next();
                });
            }
            Next();
        }

        internal void ShowFailure(string message, Action onError)
        {
            Ui.Show(_card.parent, false);
            _returnToMenu = onError;
            var box = MenuSkin.Card(16);
            box.name = "loading-failure";
            box.style.width = Length.Percent(90);
            box.style.maxWidth = 720;
            box.style.maxHeight = Length.Percent(60);
            box.style.borderTopColor = Theme.Danger;
            box.style.borderTopWidth = 3;
            var details = new ScrollView(ScrollViewMode.Vertical);
            details.style.flexShrink = 1;
            details.Add(Caption("loading-message", message, 16, Theme.Text, false));
            box.Add(details);
            var back = MenuSkin.Button(English ? "Back to Menu" : "В меню", () => TryBack());
            back.name = "loading-back";
            back.style.flexShrink = 0;
            back.style.marginTop = 12;
            Ui.MarkBack(back, () => TryBack());
            box.Add(back);
            Root.Add(box);
            back.Focus();
            back.schedule.Execute(() => back.Focus());
        }

        internal bool TryBack()
        {
            var action = _returnToMenu;
            if (action == null) return false;
            _returnToMenu = null;
            action();
            return true;
        }
    }

    /// <summary>Display-only transliteration; generated city/location IDs and saved data stay unchanged.</summary>
    public static class MagnateLocationText
    {
        static readonly string[] Latin =
        {
            "a", "b", "v", "g", "d", "e", "yo", "zh", "z", "i", "y",
            "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f",
            "kh", "ts", "ch", "sh", "shch", "", "y", "", "e", "yu", "ya"
        };

        public static string Name(string value)
        {
            if (LocalizationService.Language != "en" || string.IsNullOrEmpty(value)) return value;
            // Translate recurring generated station names while keeping arbitrary proper names readable.
            string[] from = { "Аэропорт", "Главный вокзал", "Северный вокзал", "Речной порт", "Вокзал", "Товарная", "Заводская", "Лесная", "Вишнёвая", "Депо", "Запад", "Восток", "Север", "Юг", "Центр" };
            string[] to = { "Airport", "Central Station", "North Station", "River Port", "Station", "Freight Station", "Factory Station", "Forest Station", "Cherry Station", "Depot", "West", "East", "North", "South", "Centre" };
            // Replace with non-Cyrillic placeholders so the transliterator doesn't touch translations.
            for (int i = 0; i < from.Length; i++)
            {
                string marker = "~" + i + "~";
                if (value.Contains(from[i]))
                {
                    value = value.Replace(from[i], marker);
                }
            }
            const string alphabet = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
            var result = new System.Text.StringBuilder();
            foreach (char letter in value)
            {
                int index = alphabet.IndexOf(char.ToLowerInvariant(letter));
                if (index < 0) { result.Append(letter); continue; }
                string latin = Latin[index];
                if (char.IsUpper(letter) && latin.Length > 0)
                    result.Append(char.ToUpperInvariant(latin[0])).Append(latin.Substring(1));
                else result.Append(latin);
            }
            string output = result.ToString();
            for (int i = 0; i < from.Length; i++)
                output = output.Replace("~" + i + "~", to[i]);
            return output;
        }
    }
}
