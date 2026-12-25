using System;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    // Isolated educational examples, not a match simulator. No game, RNG,
    // profile, saved match or completion preference is read or mutated.
    public static class MagnateEconomyLesson
    {
        public enum Topic { Traffic, Production, Queue, Demand }
        static bool En => LocalizationService.Language == "en";
        static string T(string en, string ru) => En ? en : ru;
        public static MagnateConfig PreviewConfig()
        {
            var c = MagnateConfig.For(MagnateDifficulty.Normal);
            c.TrafficPolicy = MagnateTrafficPolicy.PriorityAdmission;
            c.ProductionChains = c.ProductionBacklog = c.SpecializedProduction = c.DynamicCityDemand = true;
            return c;
        }
        public static bool Enabled(Topic topic, MagnateConfig c)
        {
            if (c == null) return false;
            switch (topic)
            {
                case Topic.Traffic: return c.TrafficPolicy == MagnateTrafficPolicy.PriorityAdmission;
                case Topic.Production: return c.ProductionChains;
                case Topic.Queue: return c.ProductionChains && c.ProductionBacklog;
                case Topic.Demand: return c.DynamicCityDemand;
                default: return false;
            }
        }
        public static int Admitted(int trucks, int capacity, MagnateTrafficPolicy policy) =>
            trucks <= capacity ? trucks : policy == MagnateTrafficPolicy.PriorityAdmission ? capacity : 0;
        public static int DemandLevel(int delivered) =>
            Math.Min(MagnateConfig.MaxDistrictDemandLevel, Math.Max(0, delivered) / MagnateConfig.DistrictDeliveriesPerLevel);
        public static CargoKind Output(HubKind hub, bool specialized) =>
            specialized ? LogisticsGame.ProcessorOutput(hub) : CargoKind.Fragile;

        public enum OutputState { Awaiting, Released, Discarded }
        public sealed class QueueExample
        {
            public int Attempt { get; private set; }
            public int Occupied { get; private set; }
            public int Capacity { get; }
            public OutputState State { get; private set; }
            public QueueExample(int level)
            {
                Capacity = 1 + Mathf.Clamp(level, 1, 5);
                Occupied = Capacity;
            }
            public void FreeSlot()
            {
                if (State == OutputState.Awaiting && Occupied > 0) Occupied--;
            }
            // Initial release attempt + two subsequent rounds; no slot
            // consumed while waiting, released output consumes one.
            public void NextRound()
            {
                if (State != OutputState.Awaiting) return;
                Attempt++;
                if (Occupied < Capacity) { Occupied++; State = OutputState.Released; }
                else if (Attempt >= 1 + MagnateConfig.ProductionWaitRounds) State = OutputState.Discarded;
            }
        }

        public static string Title(Topic topic)
        {
            switch (topic)
            {
                case Topic.Traffic: return T("Road capacity", "Пропускная способность");
                case Topic.Production: return T("Production chains", "Производственные цепочки");
                case Topic.Queue: return T("Production queue", "Очередь производства");
                default: return T("District development", "Развитие районов");
            }
        }
        static Label Text(string text, int size = 14)
        {
            var l = Ui.Text(text, size, Theme.Text);
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginBottom = 8f;
            return l;
        }
        static Button Button(VisualElement row, string id, string caption, Action action)
        {
            var b = Ui.Button(caption, action, ButtonKind.Secondary, 14f);
            b.name = "gamepad-magnate-lesson-" + id;
            b.style.marginRight = 6f;
            b.style.marginBottom = 5f;
            row.Add(b);
            return b;
        }

        public static VisualElement Build(Topic topic, MagnateConfig c)
        {
            if (!Enabled(topic, c)) throw new ArgumentException("Inactive lesson topic.");
            var root = Ui.Card(14f);
            root.name = "magnate-economy-lesson-" + topic.ToString().ToLowerInvariant();
            root.style.backgroundColor = Theme.PanelLight;
            root.Add(Text(Title(topic), 19));
            var description = Text("");
            root.Add(description);
            var diagram = Text("", 18);
            diagram.name = "magnate-lesson-diagram";
            diagram.style.color = Theme.Gold;
            root.Add(diagram);
            var result = Text("");
            result.name = "magnate-lesson-result";
            root.Add(result);
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            root.Add(row);

            switch (topic)
            {
                case Topic.Traffic:
                {
                    int trucks = c.CapacityStreet + 1;
                    bool highway = false, resolved = false;
                    description.text = T("A single open road, ordinary trucks already within range, no other bottlenecks. Trucks are listed in turn priority, then truck ID. Try expanding capacity.",
                        "Одна открытая дорога, обычные фуры уже в пределах хода, других препятствий нет. Порядок: очерёдность компаний, затем ID фуры. Попробуйте увеличить пропускную способность.");
                    Button resolve = null;
                    void Refresh()
                    {
                        int capacity = highway ? c.CapacityHighway : c.CapacityStreet;
                        int admitted = Admitted(trucks, capacity, c.TrafficPolicy);
                        diagram.text = T($"Trucks: {trucks}  →  capacity {capacity}", $"Фуры: {trucks}  →  мест на дороге {capacity}");
                        result.text = !resolved ? T("Resolve the round to see who passes.", "Завершите раунд, чтобы увидеть результат.") :
                            T($"First {admitted} pass; {trucks - admitted} wait. Each jammed truck loses {c.JamPenalty} points and reputation.",
                                $"Первые {admitted} проезжают, остальные {trucks - admitted} ждут. Каждая застрявшая фура теряет {c.JamPenalty} очк. и репутацию.");
                        resolve?.SetEnabled(!resolved);
                    }
                    Button(row, "traffic-add", T("+ Truck", "+ Фура"), () => { trucks = Math.Min(8, trucks + 1); resolved = false; Refresh(); });
                    Button(row, "traffic-road", T("Street / highway", "Улица / магистраль"), () => { highway = !highway; resolved = false; Refresh(); });
                    resolve = Button(row, "traffic-resolve", T("Resolve", "Рассчитать"), () => { resolved = true; Refresh(); });
                    Button(row, "traffic-reset", T("Reset", "Сброс"), () => { trucks = c.CapacityStreet + 1; highway = resolved = false; Refresh(); });
                    Refresh();
                    break;
                }
                case Topic.Production:
                {
                    HubKind hub = HubKind.Station;
                    int stage = 0;
                    description.text = T("Some ordinary cargo becomes input for another hub. The first delivery scores normally. The output is a separate public shipment; any company may deliver it. This example assumes space at the processor.",
                        "Часть обычных грузов становится сырьём для другого хаба. За первый этап дают обычные очки. Продукция — отдельный общедоступный груз, его может доставить любая компания. В примере на хабе есть место.");
                    Button advance = null;
                    void Refresh()
                    {
                        string kind = LocalizationService.Get("rules.magnate.cargo." + Output(hub, c.SpecializedProduction) + ".name");
                        string hubName = hub == HubKind.Station ? T("Station", "Вокзал") : hub == HubKind.Airport ? T("Airport", "Аэропорт") : T("Port", "Порт");
                        diagram.text = T("Origin", "Источник") + "  →  " + hubName + "  →  " + T("District", "Район");
                        result.text = stage == 0 ? T($"Input awaits delivery; output recipe: {kind}.", $"Сырьё ждёт доставки; продукция: {kind}.")
                            : stage == 1 ? T("Input delivered. Output is due next round.", "Сырьё доставлено. Выпуск — в следующем раунде.")
                            : stage == 2 ? T($"Public shipment released: {kind}.", $"Общедоступный груз выпущен: {kind}.")
                            : T("Second delivery completed the chain.", "Вторая доставка завершила цепочку.");
                        if (advance != null)
                        {
                            advance.text = stage == 0 ? T("Deliver input", "Доставить сырьё") : stage == 1 ? T("Next round", "Следующий раунд") : T("Deliver output", "Доставить продукцию");
                            advance.SetEnabled(stage < 3);
                        }
                    }
                    Button(row, "production-hub", T("Change processor", "Сменить хаб"), () => { hub = hub == HubKind.Station ? HubKind.Airport : hub == HubKind.Airport ? HubKind.Port : HubKind.Station; stage = 0; Refresh(); });
                    advance = Button(row, "production-next", "", () => { if (stage < 3) stage++; Refresh(); });
                    Button(row, "production-reset", T("Reset", "Сброс"), () => { stage = 0; Refresh(); });
                    Refresh();
                    break;
                }
                case Topic.Queue:
                {
                    var q = new QueueExample(1);
                    description.text = T($"Full processor: first release attempt next round, then up to {MagnateConfig.ProductionWaitRounds} extra rounds. Pending output uses no waiting-cargo slot. Free a slot before the final attempt.",
                        $"Хаб заполнен: первая попытка выпуска в следующем раунде, затем ещё до {MagnateConfig.ProductionWaitRounds} раундов. Ожидающая продукция не занимает место. Освободите место до последней попытки.");
                    Button free = null, next = null;
                    void Refresh()
                    {
                        diagram.text = T($"Slots: {q.Occupied}/{q.Capacity} · attempt {q.Attempt}/{1 + MagnateConfig.ProductionWaitRounds}", $"Места: {q.Occupied}/{q.Capacity} · попытка {q.Attempt}/{1 + MagnateConfig.ProductionWaitRounds}");
                        result.text = q.State == OutputState.Released ? T("Output released to a free slot.", "Продукция выпущена на свободное место.")
                            : q.State == OutputState.Discarded ? T("Output discarded after final failed attempt.", "Продукция потеряна после последней неудачной попытки.")
                            : T("Output is pending.", "Продукция ожидает выпуска.");
                        free?.SetEnabled(q.State == OutputState.Awaiting && q.Occupied > 0);
                        next?.SetEnabled(q.State == OutputState.Awaiting);
                    }
                    free = Button(row, "queue-free", T("Free a slot", "Освободить место"), () => { q.FreeSlot(); Refresh(); });
                    next = Button(row, "queue-next", T("Next round", "Следующий раунд"), () => { q.NextRound(); Refresh(); });
                    Button(row, "queue-reset", T("Reset", "Сброс"), () => { q = new QueueExample(1); Refresh(); });
                    Refresh();
                    break;
                }
                case Topic.Demand:
                {
                    int deliveries = 0, applied = 0;
                    description.text = T($"Final deliveries from all companies count toward a district. Every {MagnateConfig.DistrictDeliveriesPerLevel} deliveries increases its level at the next round, up to {MagnateConfig.MaxDistrictDemandLevel}. Only the relative destination selection weight changes, not rewards or cargo slots.",
                        $"Конечные доставки всех компаний учитываются в районе. Каждые {MagnateConfig.DistrictDeliveriesPerLevel} доставки повышают уровень в следующем раунде, максимум {MagnateConfig.MaxDistrictDemandLevel}. Меняется только относительный вес выбора получателя, не награды и не число мест.");
                    void Refresh()
                    {
                        diagram.text = T($"Deliveries: {deliveries} · level {applied} · weight ×{1 + applied}", $"Доставки: {deliveries} · уровень {applied} · вес ×{1 + applied}") + " " + new string('↑', applied);
                        result.text = T($"Next round: level {DemandLevel(deliveries)}.", $"В следующем раунде: уровень {DemandLevel(deliveries)}.");
                    }
                    Button(row, "demand-deliver", T("Deliver cargo", "Доставить груз"), () => { deliveries = Math.Min(12, deliveries + 1); Refresh(); });
                    Button(row, "demand-next", T("Next round", "Следующий раунд"), () => { applied = DemandLevel(deliveries); Refresh(); });
                    Button(row, "demand-reset", T("Reset", "Сброс"), () => { deliveries = applied = 0; Refresh(); });
                    Refresh();
                    break;
                }
            }
            return root;
        }

        public static VisualElement BuildAll(MagnateConfig config)
        {
            var root = Ui.Column();
            root.Add(Text(T("Interactive examples · simplified situations, no effect on your match or profile.",
                "Интерактивные примеры · упрощённые ситуации, без влияния на партию и профиль.")));
            var examples = Ui.Row();
            examples.style.flexWrap = Wrap.Wrap;
            root.Add(examples);
            foreach (Topic topic in Enum.GetValues(typeof(Topic)))
            {
                if (!Enabled(topic, config)) continue;
                var example = Build(topic, config);
                example.style.flexBasis = 440;
                example.style.flexGrow = example.style.flexShrink = 1;
                example.style.minWidth = 0;
                example.style.marginRight = example.style.marginBottom = 8;
                examples.Add(example);
            }
            return root;
        }
    }
}
