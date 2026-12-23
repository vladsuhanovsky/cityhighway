using System;
using System.Collections.Generic;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Полноценный 3D, этап 2: всё, что раньше рисовал плоский слой поверх города, теперь живёт в сцене.
    ///   • Дороги: построенная дорога — 3D-асфальт (RoadBuilder) с бордюрами цвета владельца и белой разметкой.
    ///     Городские дороги магната — без цветных бордюров.
    ///   • Станции: у каждой станции (кроме хабов магната — у них свои комплексы) павильон остановки в самом
    ///     широком промежутке между дорогами: модель из Scenario или процедурный навес со знаком.
    ///   • Машины: легковушки и автобусы едут по построенным дорогам в обе стороны по своим полосам; чем больше
    ///     загрузка дороги, тем их больше, в пробке ползут.
    ///   • Фуры магната: модель из Scenario (или процедурная), окрашенная в цвет компании, с ящиком груза цвета вида.
    /// Плоский слой оставляет себе только подсказки: подсветку путей, пунктир свободных дорог, цены, рамки.
    /// </summary>
    public sealed partial class City3DScene
    {
        /// <summary>Есть ли в сцене 3D-фуры (тогда плоский слой рисует только их кольца выбора и часы пробок).</summary>
        public bool HasTrucks => _truckViews.Count > 0;

        // ================================================================== Бордюры и разметка

        readonly Dictionary<string, (GameObject go, int owner, BuiltRoad road)> _curbs = new Dictionary<string, (GameObject, int, BuiltRoad)>();
        readonly Dictionary<int, Material> _ownerMaterials = new Dictionary<int, Material>();

        /// <summary>
        /// Материал полос и бордюров цвета компании. Копия CityBuildings.mat, а в нём включено свечение белым
        /// (_EmissionColor = 1) без карты свечения — копия светилась чисто белым, и цвет владельца не был виден:
        /// у построенных дорог было белое обрамление. Теперь свечение — слабое, в цвет владельца (полосы видны и
        /// в тени, и ночью), без бликов.
        /// </summary>
        Material OwnerMaterial(int owner, Color color)
        {
            if (!_ownerMaterials.TryGetValue(owner, out var material))
            {
                material = LoadMaterial("CityBuildings", color);
                material.SetTexture("_BaseMap", CityAtlas.Albedo);
                material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                material.SetColor("_EmissionColor", color * 0.3f);
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetFloat("_Smoothness", 0.2f);
                NoSpecular(material);
                _ownerMaterials[owner] = material;
            }
            return material;
        }

        /// <summary>
        /// Бордюры цвета владельца и разметка на каждой построенной дороге (кроме мостов и дорог в стройке).
        /// ownerColor(владелец) — цвет компании; publicOwner — номер «города» (его дороги без цветных бордюров).
        /// </summary>
        public void SyncRoadDetails(Game game, Func<int, Color> ownerColor, int publicOwner)
        {
            if (_root == null || game == null) return;
            foreach (var road in game.Map.Roads)
            {
                var owner = game.GetRoadOwner(road.Id);
                // Мосты тоже: на них — только полосы цвета владельца (без бордюров и разметки по земле).
                bool hasRoad = _builtRoads.TryGetValue(road.Id, out var built);
                bool want = owner.HasValue && hasRoad && built != null && built.Root != null && !_constructing.Contains(road.Id);
                bool has = _curbs.TryGetValue(road.Id, out var curb);
                // Даже при прежнем владельце заново построенная дорога может иметь другое полотно.
                if (has && (!want || curb.owner != owner.Value || !ReferenceEquals(curb.road, built) || curb.go == null))
                {
                    if (curb.go != null)
                    {
                        curb.go.SetActive(false);
                        Destroy(curb.go);
                    }
                    _curbs.Remove(road.Id);
                    has = false;
                }
                if (!want || has) continue;
                bool isPublic = owner.Value >= publicOwner;
                var go = BuildCurbs(road.Id, built, isPublic ? null : OwnerMaterial(owner.Value, ownerColor(owner.Value)),
                    road.IsBridge || built.HasBridge);
                _curbs[road.Id] = (go, owner.Value, built);
            }
        }

        const float RoadTop = 0.006f;
        MeshBuilder _roadDetailBuffer;

        // ToMesh копирует данные каждой детали до начала следующей.
        MeshBuilder BeginRoadDetail()
        {
            if (_roadDetailBuffer == null) _roadDetailBuffer = new MeshBuilder();
            else _roadDetailBuffer.Clear();
            return _roadDetailBuffer;
        }

        /// <summary>
        /// Все детали строятся по окончательному BuiltRoad, а не повторно по координатам станций.
        /// На мостах остаются только цветные полосы, в том числе на подъездах.
        /// </summary>
        GameObject BuildCurbs(string roadId, BuiltRoad built, Material curbMaterial, bool bridge)
        {
            var root = new GameObject("Road details " + roadId);
            root.transform.SetParent(_root.transform, false);
            if (built.Length < 0.01f) return root;
            float edge = RoadWidth / 2f - 0.004f;
            var white = CityAtlas.Solid(CityAtlas.Row.Misc, CityAtlas.Railing);

            if (curbMaterial != null)
            {
                var bands = BeginRoadDetail();
                var paint = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofLight);
                float outer = RoadWidth / 2f - (bridge ? 0.006f : 0.008f), inner = outer - 0.014f;
                foreach (var q in RoadMarkingGeometry.Strips(built, 0f, built.Length, inner, outer, 0.0006f))
                    bands.Quad(q.A, q.B, q.C, q.D, paint);
                foreach (var q in RoadMarkingGeometry.Strips(built, 0f, built.Length, -outer, -inner, 0.0006f))
                    bands.Quad(q.A, q.B, q.C, q.D, paint);
                if (bands.VertexCount > 0) AddMesh("Owner bands", bands.ToMesh("City3D Owner " + roadId), curbMaterial, root.transform, false);
            }
            if (bridge) return root;

            if (curbMaterial != null)
            {
                var curbs = BeginRoadDetail();
                var solid = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofLight);
                var across = RoadMarkingGeometry.Across(built);
                foreach (var piece in built.Pieces)
                {
                    if (piece.Kind != RoadPieceKind.Road || piece.To - piece.From < 1e-5f) continue;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var offset = across * (edge * side) + Vector3.up * 0.0015f;
                        var a = RoadMarkingGeometry.SurfaceAt(built, piece, piece.From) + offset;
                        var b = RoadMarkingGeometry.SurfaceAt(built, piece, piece.To) + offset;
                        curbs.Beam(a, b, 0.006f, 0.003f, solid, solid);
                    }
                }
                if (curbs.VertexCount > 0) AddMesh("Curbs", curbs.ToMesh("City3D Curbs " + roadId), curbMaterial, root.transform, false);
            }

            var marks = BeginRoadDetail();
            foreach (var q in RoadMarkingGeometry.LaneMarks(built))
                marks.Quad(q.A, q.B, q.C, q.D, white);
            if (marks.VertexCount > 0) AddMesh("Lane marks", marks.ToMesh("City3D Marks " + roadId), _buildings, root.transform, false);
            return root;
        }

        // ================================================================== Павильоны станций

        /// <summary>
        /// Павильон у каждой станции (не у хабов магната): в самом широком промежутке между её дорогами,
        /// входом к перекрёстку. Модель из Scenario (Models3D.StationStop) или процедурный навес со знаком.
        /// Павильоны районов-расширений прячутся вместе с районом.
        /// </summary>
        void BuildStations()
        {
            var hubs = new HashSet<string>(_hubSites ?? new List<string>());
            bool model = Models3D.Has(Models3D.StationStop);
            var builders = new Dictionary<string, MeshBuilder>();
            var roots = new Dictionary<string, GameObject>();
            var concrete = CityAtlas.Solid(CityAtlas.Row.Misc, CityAtlas.BridgeConcrete);
            var roof = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofLight);
            var glass = CityAtlas.Uv(CityAtlas.Row.Tall, 0);
            var post = CityAtlas.Solid(CityAtlas.Row.Misc, CityAtlas.BridgeSteel);
            var sign = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofRed);
            var local = new MeshBuilder();
            foreach (var location in _map.Locations)
            {
                if (hubs.Contains(location.Id)) continue;
                var center = BoardLayout.World(location.X, location.Y);
                float direction = WidestGap(location.Id, center);
                var forward = new Vector3(Mathf.Cos(direction), 0f, Mathf.Sin(direction));
                var at = center + forward * 0.105f;
                at.y = Relief.At(at.x, at.z);
                // Вход (−Z модели) — к перекрёстку.
                float yaw = -direction * Mathf.Rad2Deg + 90f;
                _stopSpots.Add((location.Id, at, Quaternion.Euler(0f, yaw, 0f)));
                string key = _map.GetDistrict(location.DistrictId)?.IsExpansion == true ? location.DistrictId : "_";
                if (model)
                {
                    if (!roots.TryGetValue(key, out var root))
                    {
                        root = new GameObject("Station stops " + key);
                        root.transform.SetParent(_root.transform, false);
                        roots[key] = root;
                    }
                    RegisterPedestrianPrefab(Models3D.Instantiate(Models3D.StationStop, root.transform, at, yaw + 180f, 0.06f));
                    continue;
                }
                local.Clear();
                // Плита, стеклянная стенка сзади, крыша на четырёх стойках и знак на столбе.
                local.Box(0f, 0f, 0.05f, 0.026f, 0f, 0.003f, concrete, concrete);
                local.Box(0f, 0.011f, 0.04f, 0.002f, 0.003f, 0.016f, glass, glass);
                foreach (var (x, z) in new[] { (-0.019f, -0.009f), (0.019f, -0.009f), (-0.019f, 0.011f), (0.019f, 0.011f) })
                    local.Box(x, z, 0.0016f, 0.0016f, 0.003f, 0.017f, post, post);
                local.Box(0f, 0.001f, 0.046f, 0.026f, 0.02f, 0.0018f, roof, roof);
                local.Prism(0.03f, -0.008f, 0.0011f, 0f, 0.03f, 5, post, post);
                local.Prism(0.03f, -0.008f, 0.0055f, 0.03f, 0.0016f, 10, sign, sign);
                if (!builders.TryGetValue(key, out var b)) builders[key] = b = new MeshBuilder();
                b.Append(local, Matrix4x4.TRS(at, Quaternion.Euler(0f, yaw, 0f), Vector3.one));
            }
            foreach (var pair in builders)
            {
                var go = AddMesh("Station stops " + pair.Key, pair.Value.ToMesh("City3D Stops " + pair.Key), _buildings, _root.transform, true);
                if (pair.Key != "_") _districts[pair.Key + "#stops"] = go;
            }
            foreach (var pair in roots)
                if (pair.Key != "_") _districts[pair.Key + "#stopmodels"] = pair.Value;
        }

        /// <summary>Направление (радианы, в плоскости XZ) середины самого широкого промежутка между дорогами станции.</summary>
        float WidestGap(string locationId, Vector3 center)
        {
            var angles = new List<float>();
            foreach (var road in _map.RoadsAt(locationId))
            {
                var other = _map.GetLocation(road.A == locationId ? road.B : road.A);
                if (other == null) continue;
                var w = BoardLayout.World(other.X, other.Y) - center;
                angles.Add(Mathf.Atan2(w.z, w.x));
            }
            if (angles.Count == 0) return -Mathf.PI / 2f;
            angles.Sort();
            float direction = 0f, best = -1f;
            for (int i = 0; i < angles.Count; i++)
            {
                float a = angles[i], b = i + 1 < angles.Count ? angles[i + 1] : angles[0] + Mathf.PI * 2f;
                if (b - a > best) { best = b - a; direction = (a + b) / 2f; }
            }
            return direction;
        }

        // ================================================================== Машины на дорогах

        // Смена скорости задаёт новую точку отсчёта, а не пересчитывает
        // уже пройденный путь. При перемотке начинаем с исходной фазы.
        internal struct TrafficClock
        {
            bool _started;
            float _lastTime, _startTime, _startRun, _speed;

            internal float Sample(float time, float speed, float phase)
            {
                if (!_started || time < _lastTime)
                {
                    _started = true;
                    _startRun = phase;
                    _startTime = 0f;
                    _speed = speed;
                }
                float run = _startRun + (time - _startTime) * _speed;
                if (_speed != speed)
                {
                    _startTime = time;
                    _startRun = Mathf.Repeat(run, 2f);
                    _speed = speed;
                }
                _lastTime = time;
                return run;
            }
        }

        sealed class Car
        {
            public TrafficClock Clock;
            public GameObject Go;
            public float Phase, Speed;
            public bool Bus;
        }

        internal struct TrafficSegment
        {
            bool _initialized;
            Vector3 _delta;
            internal float Length { get; private set; }
            internal Vector3 Lane { get; private set; }
            internal Quaternion Outbound { get; private set; }
            internal Quaternion Return { get; private set; }

            internal bool Prepare(Vector3 delta)
            {
                if (_initialized && _delta.Equals(delta)) return false;
                _initialized = true;
                _delta = delta;
                Length = Mathf.Max(.01f, delta.magnitude);
                var along = delta / Length;
                Lane = new Vector3(-along.z, 0f, along.x) * .022f;
                bool valid = along.sqrMagnitude > 1e-8f;
                Outbound = valid ? Quaternion.LookRotation(along, Vector3.up) : Quaternion.identity;
                Return = valid ? Quaternion.LookRotation(-along, Vector3.up) : Quaternion.identity;
                return true;
            }
        }

        internal struct TrafficFrame
        {
            bool _initialized, _jammed;
            int _count;
            float _time;
            Vector3 _start, _end;

            internal bool Changed(float time, Vector3 start, Vector3 end, int count, bool jammed)
            {
                if (_initialized && _time == time && _count == count && _jammed == jammed &&
                    _start.Equals(start) && _end.Equals(end)) return false;
                _initialized = true;
                _time = time;
                _start = start;
                _end = end;
                _count = count;
                _jammed = jammed;
                return true;
            }
        }

        sealed class RoadTraffic
        {
            public readonly List<Car> Cars;
            public TrafficSegment Segment;
            public TrafficFrame Frame;
            public RoadTraffic(int capacity) => Cars = new List<Car>(capacity);
        }

        readonly Dictionary<string, RoadTraffic> _cars = new Dictionary<string, RoadTraffic>();
        Mesh[] _carMeshes;
        Mesh _busMesh;
        GameObject _carRoot;
        MaterialPropertyBlock _tint;
        readonly List<Renderer> _tintRenderers = new List<Renderer>();
        readonly List<string> _removedTrafficRoads = new List<string>();
        readonly List<int> _removedTruckIds = new List<int>();

        static readonly Color[] CarColors =
        {
            new Color(0.92f, 0.92f, 0.94f), new Color(0.80f, 0.18f, 0.16f), new Color(0.20f, 0.36f, 0.72f),
            new Color(0.15f, 0.16f, 0.18f), new Color(0.95f, 0.78f, 0.20f), new Color(0.55f, 0.58f, 0.62f),
            new Color(0.25f, 0.55f, 0.32f)
        };

        /// <summary>
        /// Машины на построенных дорогах (кроме мостов и дорог в стройке): одна-две на дорогу и ещё по одной
        /// на каждую единицу загрузки (не больше шести), иногда автобус. Едут туда-обратно по своим полосам;
        /// в пробке ползут. time — время партии в секундах.
        /// </summary>
        /// <summary>Слои карты: машины на дорогах и пешеходы (выключенные — спрятаны и не двигаются).</summary>
        public bool ShowTraffic = true, ShowPeople = true;

        // Один цикл включает проезд туда и обратно. В точке разворота уже меняется полоса.
        public static float TrafficProgress(float run, out bool forward)
        {
            float phase = Mathf.Repeat(run, 2f);
            forward = phase < 1f;
            return 1f - Mathf.Abs(phase - 1f);
        }

        public void SyncTraffic(Game game, float time)
        {
            if (_root == null || game == null || float.IsNaN(time) || float.IsInfinity(time)) return;
            if (_carRoot == null)
            {
                _carRoot = new GameObject("Traffic");
                _carRoot.transform.SetParent(_root.transform, false);
            }
            if (_carRoot.activeSelf != ShowTraffic) _carRoot.SetActive(ShowTraffic);
            if (!ShowTraffic) return;
            int activeRoads = 0;
            foreach (var road in game.Map.Roads)
            {
                var owner = game.GetRoadOwner(road.Id);
                bool drive = owner.HasValue && !road.IsBridge && _builtRoads.ContainsKey(road.Id) && !_constructing.Contains(road.Id)
                             && game.IsRoadOpen(road.Id);
                int want = 0;
                if (drive)
                {
                    want = road.Length >= 4 ? 2 : 1;
                    if (game.IsRushHourRoad(road.Id)) want++;
                    want = Mathf.Min(6, want + game.TrafficOn(road.Id));
                }
                _cars.TryGetValue(road.Id, out var traffic);
                if (want == 0)
                {
                    if (traffic != null)
                    {
                        foreach (var car in traffic.Cars) if (car.Go != null) Destroy(car.Go);
                        _cars.Remove(road.Id);
                    }
                    continue;
                }
                activeRoads++;
                if (traffic == null) _cars[road.Id] = traffic = new RoadTraffic(want);
                var cars = traffic.Cars;
                if (cars.Count < want)
                {
                    int seed = road.Id.GetHashCode();
                    while (cars.Count < want) cars.Add(MakeCar(seed, cars.Count));
                }
                while (cars.Count > want)
                {
                    var last = cars[cars.Count - 1];
                    if (last.Go != null) Destroy(last.Go);
                    cars.RemoveAt(cars.Count - 1);
                }

                var la = game.Map.GetLocation(road.A);
                var lb = game.Map.GetLocation(road.B);
                if (la == null || lb == null) continue;
                var start = BoardLayout.World(la.X, la.Y);
                var end = BoardLayout.World(lb.X, lb.Y);
                TrimForJunctions(ref start, ref end);
                // Смещение дороги не меняет полосы и повороты. Проверяем вектор после обрезки.
                bool jammed = game.IsJammed(road.Id);
                if (!traffic.Frame.Changed(time, start, end, want, jammed)) continue;
                ref var segment = ref traffic.Segment;
                segment.Prepare(end - start);
                foreach (var car in cars)
                {
                    float speed = (jammed ? 0.02f : car.Speed) / segment.Length;
                    float run = car.Clock.Sample(time, speed, car.Phase);
                    float t = TrafficProgress(run, out bool forward);
                    // Правостороннее движение: полоса справа по ходу.
                    var lane = forward ? -segment.Lane : segment.Lane;
                    var position = Vector3.Lerp(start, end, Mathf.Lerp(0.04f, 0.96f, t)) + lane + Vector3.up * RoadTop;
                    car.Go.transform.SetPositionAndRotation(position, forward ? segment.Outbound : segment.Return);
                }
            }
            // Машины на закрытых дорогах уже убраны выше. Лишние ключи
            // остаются только при удалении дорог из самой карты.
            if (_cars.Count == activeRoads) return;
            _removedTrafficRoads.Clear();
            foreach (var pair in _cars)
                if (game.Map.GetRoad(pair.Key) == null) _removedTrafficRoads.Add(pair.Key);
            foreach (var id in _removedTrafficRoads)
            {
                foreach (var car in _cars[id].Cars) if (car.Go != null) Destroy(car.Go);
                _cars.Remove(id);
            }
            _removedTrafficRoads.Clear();
        }

        Car MakeCar(int seed, int index)
        {
            var random = new System.Random(seed * 31 + index * 7919);
            var car = new Car
            {
                Phase = (float)random.NextDouble() * 2f,
                Speed = 0.10f + (float)random.NextDouble() * 0.06f,
                Bus = random.NextDouble() < 0.12
            };
            var color = CarColors[random.Next(CarColors.Length)];
            string modelId = car.Bus ? Models3D.Bus : Models3D.Car;
            if (Models3D.Has(modelId))
            {
                // Модель стоит основанием на земле, центр — в нуле обёртки; поворачиваем обёртку целиком.
                var holder = new GameObject(car.Bus ? "Bus" : "Car");
                holder.transform.SetParent(_carRoot.transform, false);
                float along = Models3D.LongAlongX(modelId) ? 90f : 0f;
                var model = Models3D.Instantiate(modelId, holder.transform, Vector3.zero, along, car.Bus ? 0.05f : 0.026f);
                if (model != null && !car.Bus) Tint(model, color, 0.65f);
                car.Go = holder;
                return car;
            }
            EnsureCarMeshes();
            var go = new GameObject(car.Bus ? "Bus" : "Car");
            go.transform.SetParent(_carRoot.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = car.Bus ? _busMesh : _carMeshes[random.Next(_carMeshes.Length)];
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _buildings;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            car.Go = go;
            return car;
        }

        /// <summary>Процедурные машины (если моделей нет): корпус цвета из атласа, салон со стёклами; автобус — длинный.</summary>
        void EnsureCarMeshes()
        {
            if (_carMeshes != null) return;
            var paints = new[] { CityAtlas.RoofLight, CityAtlas.RoofRed, CityAtlas.RoofDark, CityAtlas.RoofCopper, CityAtlas.RoofBrown, CityAtlas.RoofMetal };
            var glass = CityAtlas.Uv(CityAtlas.Row.Tall, 2);
            var tire = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofBlack);
            _carMeshes = new Mesh[paints.Length];
            for (int i = 0; i < paints.Length; i++)
            {
                var paint = CityAtlas.Solid(CityAtlas.Row.Roof, paints[i]);
                var b = new MeshBuilder();
                b.Box(0f, 0f, 0.012f, 0.026f, 0.0015f, 0.0055f, paint, paint);
                b.Box(0f, -0.002f, 0.0105f, 0.013f, 0.007f, 0.004f, glass, paint);
                foreach (float z in new[] { -0.008f, 0.008f })
                    foreach (float x in new[] { -0.006f, 0.006f })
                        b.Box(x, z, 0.0016f, 0.005f, 0f, 0.003f, tire, tire);
                _carMeshes[i] = b.ToMesh("City3D Car " + i);
                _owned.Add(_carMeshes[i]);
            }
            var yellow = CityAtlas.Solid(CityAtlas.Row.Misc, CityAtlas.Spire);
            var bus = new MeshBuilder();
            bus.Box(0f, 0f, 0.014f, 0.05f, 0.0015f, 0.011f, CityAtlas.Uv(CityAtlas.Row.Tall, 1), yellow);
            _busMesh = bus.ToMesh("City3D Bus");
            _owned.Add(_busMesh);
        }

        /// <summary>Подкрасить модель: и у материалов URP (_BaseColor), и у glTFast (baseColorFactor).</summary>
        void Tint(GameObject model, Color color, float amount)
        {
            _tint ??= new MaterialPropertyBlock();
            var c = Color.Lerp(Color.white, color, amount);
            model.GetComponentsInChildren(false, _tintRenderers);
            foreach (var renderer in _tintRenderers)
            {
                renderer.GetPropertyBlock(_tint);
                _tint.SetColor("_BaseColor", c);
                _tint.SetColor("baseColorFactor", c);
                renderer.SetPropertyBlock(_tint);
            }
            _tintRenderers.Clear();
        }

        // ================================================================== Фуры магната

        /// <summary>Фура для сцены: где стоит, куда смотрит (в мире), цвет компании и цвет груза (null — пустая).</summary>
        public struct TruckView
        {
            public int Id;
            public Vector3 Position, Heading;
            public Color Company;
            public Color? Cargo;
        }

        // Сравниваем точно: даже короткие перемещения должны попасть в кадр.
        internal struct TruckPose
        {
            bool _initialized;
            Vector3 _position, _heading;
            internal Quaternion Rotation { get; private set; }

            internal bool Update(Vector3 position, Vector3 heading)
            {
                heading.y = 0f;
                if (heading.sqrMagnitude < 1e-8f) heading = Vector3.forward;
                if (!_initialized || !_heading.Equals(heading))
                {
                    _heading = heading;
                    Rotation = Quaternion.LookRotation(heading.normalized, Vector3.up);
                }
                else if (_position.Equals(position)) return false;
                _position = position;
                _initialized = true;
                return true;
            }
        }

        internal struct TruckPaint
        {
            Color _company;
            bool _initialized;

            public bool CompanyChanged(Color company)
            {
                if (_initialized && _company.Equals(company)) return false;
                _initialized = true;
                _company = company;
                return true;
            }

            public Color? CargoColor;
            bool _cargoSet;
            public bool CargoChanged(Color? c)
            {
                bool changed = !_cargoSet || c.HasValue != CargoColor.HasValue || (c.HasValue && c.Value != CargoColor.Value);
                _cargoSet = true;
                CargoColor = c;
                return changed;
            }
        }

        sealed class TruckObject
        {
            public GameObject Root, Cargo, Model, Trailer, Cab;
            public TruckPose Pose;
            public TruckPaint Paint;
        }

        readonly Dictionary<int, TruckObject> _truckViews = new Dictionary<int, TruckObject>();
        Mesh _cargoMesh, _cabMesh, _trailerMesh;
        readonly HashSet<int> _seenTrucks = new HashSet<int>();

        /// <summary>
        /// Поставить фуры: модель из Scenario (или процедурная кабина и кузов), кузов — в цвет компании, сверху ящик
        /// цвета груза. Фуры, которых нет в списке, убираются.
        /// </summary>
        public void SyncTrucks(IReadOnlyList<TruckView> trucks)
        {
            if (_root == null) return;
            _seenTrucks.Clear();
            for (int i = 0; i < trucks.Count; i++)
            {
                var view = trucks[i];
                _seenTrucks.Add(view.Id);
                if (!_truckViews.TryGetValue(view.Id, out var truck))
                {
                    truck = MakeTruck();
                    _truckViews[view.Id] = truck;
                }
                if (truck.Paint.CompanyChanged(view.Company))
                {
                    if (truck.Model != null) Tint(truck.Model, view.Company, .55f);
                    else
                    {
                        Tint(truck.Trailer, view.Company, 1f);
                        Tint(truck.Cab, Color.Lerp(view.Company, Color.white, .3f), 1f);
                    }
                }
                if (truck.Pose.Update(view.Position, view.Heading))
                    truck.Root.transform.SetPositionAndRotation(view.Position + Vector3.up * RoadTop, truck.Pose.Rotation);
                // Погрузка и разгрузка возможны на стоянке.
                if (truck.Paint.CargoChanged(view.Cargo))
                {
                    if (truck.Cargo.activeSelf != view.Cargo.HasValue) truck.Cargo.SetActive(view.Cargo.HasValue);
                    if (view.Cargo.HasValue) Tint(truck.Cargo, view.Cargo.Value, 1f);
                }
            }
            // Все увиденные ключи уже есть в словаре, включая новые фуры.
            if (_seenTrucks.Count == _truckViews.Count) return;
            _removedTruckIds.Clear();
            foreach (var pair in _truckViews)
                if (!_seenTrucks.Contains(pair.Key)) _removedTruckIds.Add(pair.Key);
            foreach (var id in _removedTruckIds)
            {
                if (_truckViews[id].Root != null) Destroy(_truckViews[id].Root);
                _truckViews.Remove(id);
            }
        }

        const float TruckLength = 0.05f;

        TruckObject MakeTruck()
        {
            var root = new GameObject("Truck");
            root.transform.SetParent(_root.transform, false);
            var truck = new TruckObject { Root = root };
            float roofHeight = 0.014f;
            if (Models3D.Has(Models3D.Truck))
            {
                float along = Models3D.LongAlongX(Models3D.Truck) ? 90f : 0f;
                truck.Model = Models3D.Instantiate(Models3D.Truck, root.transform, Vector3.zero, along, TruckLength);
            }
            if (truck.Model == null)
            {
                EnsureTruckMeshes();
                truck.Trailer = Part(root.transform, "Trailer", _trailerMesh, new Vector3(0f, 0f, -0.006f));
                truck.Cab = Part(root.transform, "Cab", _cabMesh, new Vector3(0f, 0f, 0.018f));
                roofHeight = 0.0135f;
            }
            EnsureTruckMeshes();
            truck.Cargo = Part(root.transform, "Cargo", _cargoMesh, new Vector3(0f, roofHeight, -0.006f));
            truck.Cargo.SetActive(false);
            return truck;
        }

        GameObject Part(Transform parent, string name, Mesh mesh, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _buildings;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return go;
        }

        void EnsureTruckMeshes()
        {
            if (_cargoMesh != null) return;
            var white = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofLight);
            var glass = CityAtlas.Uv(CityAtlas.Row.Tall, 2);
            var tire = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofBlack);
            var cargo = new MeshBuilder();
            cargo.Box(0f, 0f, 0.009f, 0.016f, 0f, 0.005f, white, white);
            _cargoMesh = cargo.ToMesh("City3D Truck Cargo");
            var trailer = new MeshBuilder();
            trailer.Box(0f, 0f, 0.013f, 0.034f, 0.003f, 0.0105f, white, white);
            foreach (float z in new[] { -0.012f, -0.006f })
                foreach (float x in new[] { -0.0062f, 0.0062f })
                    trailer.Box(x, z, 0.0018f, 0.0045f, 0f, 0.0035f, tire, tire);
            _trailerMesh = trailer.ToMesh("City3D Truck Trailer");
            var cab = new MeshBuilder();
            cab.Box(0f, 0f, 0.012f, 0.011f, 0.002f, 0.0095f, white, white);
            cab.Box(0f, 0.0045f, 0.0105f, 0.0025f, 0.0065f, 0.004f, glass, glass);
            foreach (float x in new[] { -0.0058f, 0.0058f })
                cab.Box(x, 0f, 0.0018f, 0.0045f, 0f, 0.0035f, tire, tire);
            _cabMesh = cab.ToMesh("City3D Truck Cab");
            _owned.Add(_cargoMesh);
            _owned.Add(_trailerMesh);
            _owned.Add(_cabMesh);
        }

        // ================================================================== Люди

        readonly List<(string location, Vector3 at, Quaternion turn)> _stopSpots = new List<(string, Vector3, Quaternion)>();
        readonly Dictionary<string, (Vector3 origin, Quaternion turn)> _hubSpots = new Dictionary<string, (Vector3, Quaternion)>();

        // Состояние живёт только в пределах одного прохода. Соседние маршруты
        // одного павильона или хаба используют один результат проверки.
        internal struct WalkLocationBatch
        {
            string _location;
            bool _initialized;
            internal bool Changed(string location)
            {
                if (_initialized && _location == location) return false;
                _location = location;
                _initialized = true;
                return true;
            }
        }

        internal static float WalkProgress(float run, bool reversed, out bool towardB)
        {
            float cycle = Mathf.Repeat(run, 2f);
            towardB = reversed ? cycle == 0f || cycle > 1f : cycle < 1f;
            return 1f - Mathf.Abs(cycle - 1f);
        }

        sealed class Walker
        {
            public GameObject Go;
            public string Location;
            public readonly Vector3 A, B;
            public readonly Quaternion TowardA, TowardB;
            public Walker(Vector3 a, Vector3 b)
            {
                A = a;
                B = b;
                var heading = b - a;
                heading.y = 0f;
                bool valid = heading.sqrMagnitude > 1e-8f;
                TowardB = valid ? Quaternion.LookRotation(heading, Vector3.up) : Quaternion.identity;
                TowardA = valid ? Quaternion.LookRotation(-heading, Vector3.up) : Quaternion.identity;
            }

            public float Phase, Speed;
            public bool OnPad;     // по площадке хаба (высота площадки), а не по земле
            public Transform Body;
            public float? LastAmbientTime;
        }

        readonly List<Walker> _walkers = new List<Walker>();
        CityPlanner.Building[] _pedestrianPlannedBuildings;
        readonly List<GameObject> _pedestrianPrefabs = new List<GameObject>();
        bool _pedestrianPrefabOverflow;

        void RegisterPedestrianPrefab(GameObject instance)
        {
            if (instance == null || _pedestrianPrefabs.Count >= CityPedestrianConnectorAudit.MaxPrefabRoots)
            { _pedestrianPrefabOverflow = true; return; }
            _pedestrianPrefabs.Add(instance);
        }
        readonly List<CityPedestrianCrosswalk> _pedestrianCrosswalks = new List<CityPedestrianCrosswalk>();
        bool _pedestrianCrosswalkOverflow;

        void RegisterPaintedCrosswalk(string location,Vector2 center,Vector2 direction,
            float half,float near,float far,float y)
        {
            if (_pedestrianCrosswalks.Count >= CityPedestrianCrosswalk.MaxCrosswalks)
            { _pedestrianCrosswalkOverflow = true; return; }
            string target = null;
            int matches = 0;
            foreach (var road in _map.Roads)
            {
                string other = road.A == location ? road.B : road.B == location ? road.A : null;
                var neighbour = other == null ? null : _map.GetLocation(other);
                if (neighbour == null) continue;
                var world = BoardLayout.World(neighbour.X,neighbour.Y);
                var delta = new Vector2(world.x,world.z)-center;
                // Merged, short or ambiguous arms are not a crossing permit.
                if (delta.magnitude < BoardLayout.JunctionArm ||
                    Vector2.Dot(delta.normalized,direction)<.99999f) continue;
                target = other;
                matches++;
            }
            var crossing = CityPedestrianCrosswalk.TryCreate(location,matches==1?target:null,
                center,direction,half,near,far,y);
            if (crossing == null) { _pedestrianCrosswalkOverflow = true; return; }
            _pedestrianCrosswalks.Add(crossing);
        }

        public CityPedestrianCrosswalk[] GetPaintedCrosswalks() => _pedestrianCrosswalkOverflow ?
            Array.Empty<CityPedestrianCrosswalk>() : _pedestrianCrosswalks.ToArray();

        int _walkersHubCount = -1;
        Mesh[] _personMeshes;
        GameObject _peopleRoot;
        ProfileAppearance _walkerAppearance;
        CityProfileWalker _profileWalker;
        Walker _profileRoute;
        ProfilePadRoute _profilePadRoute;
        readonly CityWalkPlayback _walkPlayback = new CityWalkPlayback();
        int _profileWalkerSeat = -1;
        string _nextWalkLocation, _requestedWalkLocation, _walkLocationName;
        long _inspectionId;
        readonly CityInspectionSchedule _inspectionSchedule = new CityInspectionSchedule();
        bool _inspectionApproaching, _inspectionPriorReverse;
        float _inspectionApproachStart, _inspectionPoseStart, _lastPeopleTime;
        Renderer _replacedWalkerRenderer;
        bool _profileWalkerAttempted;

#if UNITY_EDITOR
        public CityProfileWalker ActiveProfilePerformanceWalker => _profileRoute != null &&
            _profileWalker?.Root != null && _profileWalker.Root.activeInHierarchy ? _profileWalker : null;

        float? _profileReturnRun;
        Game _navigationPreviewGame;
        string[] _navigationPreviewLocations;
        bool _navigationCrosswalkPreview;
        bool _navigationPreviewAutomatic;
        readonly List<string> _navigationRecentLocations = new List<string>(CityPedestrianGraph.MaxRecentLocations);
        public const int MaxNavigationReplanSamples = 64;
        [Serializable]
        public sealed class NavigationReplanSample
        {
            public int attempt, routeVersion, originalNodes, networkNodes, networkEdges, obstacleCount;
            public bool success, interiorRecovery, truncated;
            public double graphMs = -1d, obstaclesMs = -1d, networkMs = -1d, searchMs = -1d,
                handoffMs = -1d, totalMs;
            public string status;
        }

        [Serializable]
        sealed class NavigationReplanReport
        {
            public int schemaVersion = 1, attempts, successes, omittedSamples;
            public bool continuous, exclusiveProfile;
            public string scenario, unityVersion, recentOrigins;
            public NavigationReplanSample[] samples;
        }

        readonly Queue<NavigationReplanSample> _navigationReplanSamples =
            new Queue<NavigationReplanSample>(MaxNavigationReplanSamples);

        public NavigationReplanSample LastNavigationReplanSample { get; private set; }

        public string BuildNavigationReplanReport(string scenario)
        {
            if (_navigationReplanSamples.Count == 0) return null;
            scenario = scenario ?? "";
            return JsonUtility.ToJson(new NavigationReplanReport
            {
                scenario = scenario.Length > 160 ? scenario.Substring(0,160) : scenario,
                unityVersion = Application.unityVersion,
                continuous = NavigationPreviewContinuous,
                exclusiveProfile = NavigationPreviewExclusiveProfile,
                attempts = NavigationReplanAttempts,
                successes = NavigationReplanSuccesses,
                omittedSamples = NavigationReplanAttempts-_navigationReplanSamples.Count,
                recentOrigins = NavigationRecentLocations,
                samples = _navigationReplanSamples.ToArray()
            },true);
        }

        public int NavigationReplanAttempts { get; private set; }
        public int NavigationReplanSuccesses { get; private set; }
        public double NavigationLastReplanMilliseconds { get; private set; }
        public double NavigationPeakReplanMilliseconds { get; private set; }
        public string NavigationRecentLocations => string.Join(" > ",_navigationRecentLocations);

        void RememberNavigationOrigin(string location)
        {
            if (string.IsNullOrEmpty(location)) return;
            _navigationRecentLocations.Remove(location);
            if (_navigationRecentLocations.Count >= CityPedestrianGraph.MaxRecentLocations)
                _navigationRecentLocations.RemoveAt(0);
            _navigationRecentLocations.Add(location);
        }
        public bool NavigationPreviewContinuous { get; private set; }
        public bool NavigationPreviewObservationEnabled { get; private set; }
        public bool NavigationPreviewExclusiveProfile { get; private set; }

        // Explicit editor pilot only. Retire the ordinary profile binding,
        // restore its generic pedestrian and keep the preview as the sole
        // dressed profile representation. The old model stays reusable.
        public bool SetNavigationPreviewExclusiveProfile(bool enabled)
        {
            if (!enabled)
            {
                if (NavigationPreviewExclusiveProfile) StopNavigationPreview();
                return true;
            }
            if (NavigationPreviewExclusiveProfile) return true;
            if (!_navigationPreviewAutomatic || _profileWalkerSeat < 0 ||
                _walkerAppearance == null || !Application.isPlaying || !ShowPeople ||
                Ui.ReducedMotion || NavigationPreview?.Root == null ||
                !NavigationPreview.Root.activeInHierarchy ||
                !SetNavigationPreviewObservation(true)) return false;
            CloseCharacterCloseup();
            RestoreProfileRoute();
            NavigationPreviewExclusiveProfile = true;
            WalkRouteVersion++;
            return true;
        }
        // Diagnostic target is separate from WalkObservationTarget. Do not
        // expose it as the ordinary walker or redirect construction commands.
        public GameObject NavigationObservationTarget
        {
            get
            {
                var root = NavigationPreview?.Root;
                return NavigationPreviewObservationEnabled && ShowPeople && !Ui.ReducedMotion &&
                    root != null && root.activeInHierarchy ? root : null;
            }
        }

        public bool SetNavigationPreviewObservation(bool enabled)
        {
            if (!enabled)
            {
                if (NavigationPreviewExclusiveProfile) StopNavigationPreview();
                NavigationPreviewObservationEnabled = false;
                return true;
            }
            var root = NavigationPreview?.Root;
            if (!Application.isPlaying || !ShowPeople || Ui.ReducedMotion ||
                root == null || !root.activeInHierarchy) return false;
            NavigationPreviewObservationEnabled = true;
            return true;
        }
        public string NavigationPreviewStatus { get; private set; } = "";
        public CityPedestrianAvatarPreview NavigationPreview { get; private set; }

        public bool TryGetNavigationPreviewGraph(out CityPedestrianGraph graph) =>
            TryBuildPedestrianGraph(_navigationPreviewGame,out graph);

        public bool TryStartNavigationPreview(CityPedestrianGraph snapshot, int from, int to) =>
            TryStartNavigationPreview(snapshot,from,to,false,out _);

        public bool TryStartNavigationPreview(CityPedestrianGraph snapshot, int from, int to,
            bool requireClearance,out string diagnostic) =>
            TryStartNavigationPreviewCore(snapshot,from,to,requireClearance,false,out _,out diagnostic);

        public bool TryStartAutomaticNavigationPreview(CityPedestrianGraph snapshot,int from,
            out int destination,out string diagnostic) =>
            TryStartAutomaticNavigationPreview(snapshot,from,false,out destination,out diagnostic);

        public bool TryStartAutomaticNavigationPreview(CityPedestrianGraph snapshot,int from,bool continuous,
            out int destination,out string diagnostic)
        {
            if (!TryStartNavigationPreviewCore(snapshot,from,-1,true,true,out destination,out diagnostic))
                return false;
            NavigationPreviewContinuous = continuous;
            return true;
        }

        // Conservative handoff: only a unique original endpoint or an
        // unambiguous original edge in the current location is eligible.
        // Failure leaves the existing walker untouched.
        public bool TryAdoptProfileNavigation(out string diagnostic)
        {
            diagnostic = "Handoff requires an active dressed local profile and no existing preview.";
            var game = _navigationPreviewGame;
            var existing = _profileWalker;
            if (!Application.isPlaying || !ShowPeople || Ui.ReducedMotion ||
                game == null || _profileWalkerSeat < 0 || _walkerAppearance == null ||
                NavigationPreview != null || _profileRoute == null ||
                existing?.Root == null || !existing.Root.activeInHierarchy ||
                !game.IsLocationOpen(_profileRoute.Location) || IsInspectingConstruction || WalkPaused)
                return false;
            diagnostic = "Current position is not a unique original endpoint or interior edge; no snapping.";
            if (!TryBuildPedestrianGraph(game,out var graph)) return false;
            var position = existing.Root.transform.position;
            string location = _profileRoute.Location;
            bool endpoint = graph.TryFindUniqueEndpoint(position,out int from);
            Vector3 edgeA = default, edgeB = default;
            if (endpoint)
            {
                if (!graph.TryGetNode(from,out _,out var nodeLocation) || nodeLocation != location)
                    return false;
            }
            else if (!graph.TryFindUniqueInteriorEdge(position,location,out edgeA,out edgeB))
                return false;
            diagnostic = "Handoff geometry unavailable.";
            if (!TryCollectPedestrianObstacles(out var obstacles) ||
                !CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _) ||
                !CityPedestrianNetwork.TryBuild(graph,obstacles,_relief.Height,out var network))
                return false;
            CityPedestrianRoutePlayback playback;
            string[] locations;
            int destination;
            CityPedestrianGraph.ClearanceRouteStatus result;
            bool found = endpoint
                ? network.TryCreateDestinationPreviewPlayback(from,game.IsLocationOpen,obstacles,
                    _relief.Height,_lastPeopleTime,out playback,out locations,out destination,out result)
                : network.TryCreateRecoveryPreviewPlayback(position,edgeA,edgeB,game.IsLocationOpen,
                    obstacles,_relief.Height,_lastPeopleTime,out playback,out locations,out destination,out result);
            if (!found)
            {
                diagnostic = "Handoff route: " + result;
                return false;
            }
            if (!CityPedestrianAvatarPreview.TryAdopt(existing,playback,_lastPeopleTime,out var preview))
            {
                diagnostic = "Handoff rejected: exact position or controller mismatch.";
                return false;
            }

            // Transfer ownership before restoring the ordinary lane. It must
            // not hide or release the walker now owned by the preview.
            CloseCharacterCloseup();
            _profileWalker = null;
            _profileWalkerAttempted = false;
            RestoreProfileRoute();
            NavigationPreview = preview;
            NavigationPreviewContinuous = true;
            NavigationPreviewObservationEnabled = true;
            NavigationPreviewExclusiveProfile = true;
            _navigationPreviewAutomatic = true;
            _navigationPreviewLocations = locations;
            RememberNavigationOrigin(location);
            WalkRouteVersion++;
            diagnostic = (endpoint ? "Adopted existing profile avatar at exact endpoint; destination " :
                "Adopted existing profile avatar on original edge; first endpoint ") + destination +
                (network.Truncated ? " (planning network truncated)." : ".");
            NavigationPreviewStatus = diagnostic;
            return true;
        }

        bool TryStartNavigationPreviewCore(CityPedestrianGraph snapshot,int from,int to,
            bool requireClearance,bool automatic,out int destination,out string diagnostic)
        {
            destination = -1;
            StopNavigationPreview();
            diagnostic = "Preview unavailable, stale endpoints or profile missing.";
            var game = _navigationPreviewGame;
            if (!Application.isPlaying || _walkerAppearance == null || Ui.ReducedMotion ||
                snapshot == null || (!automatic && from == to) || !TryBuildPedestrianGraph(game,out var fresh) ||
                fresh.NodeCount != snapshot.NodeCount || fresh.EdgeCount != snapshot.EdgeCount ||
                !SamePreviewNode(snapshot,fresh,from) ||
                (!automatic && !SamePreviewNode(snapshot,fresh,to))) return false;
            if (automatic)
                for (int i = 0; i < snapshot.NodeCount; i++)
                    if (!SamePreviewNode(snapshot,fresh,i)) return false;
            if (
                !TryCollectPedestrianObstacles(out var obstacles) ||
                !CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _) ||
                !CityPedestrianNetwork.TryBuild(fresh,obstacles,_relief.Height,out var network)) return false;
            CityPedestrianRoutePlayback playback;
            string[] locations;
            int selected = to;
            if (automatic)
            {
                if (!network.TryCreateDestinationPreviewPlayback(from,game.IsLocationOpen,obstacles,
                    _relief.Height,_lastPeopleTime,out playback,out locations,out selected,out var result))
                {
                    diagnostic = "Automatic destination: " + result +
                        (network.Truncated ? " (planning network truncated)." : ".");
                    return false;
                }
            }
            else if (requireClearance)
            {
                if (!network.TryCreateClearPreviewPlayback(from,to,game.IsLocationOpen,obstacles,
                    _relief.Height,_lastPeopleTime,out playback,out locations,out var result))
                {
                    diagnostic = "Clearance-filtered search: " + result +
                        (network.Truncated ? " (planning network truncated)." : ".");
                    return false;
                }
            }
            else if (!network.TryCreatePreviewPlayback(from,to,game.IsLocationOpen,_lastPeopleTime,
                out playback,out locations)) return false;
            if (!CityPedestrianAvatarPreview.TryCreate(_walkerAppearance,_peopleRoot.transform,playback,
                _lastPeopleTime,_camera,out var preview)) return false;
            diagnostic = (requireClearance ? "Filtered route found in geometry snapshot." :
                "Unfiltered diagnostic route.") + (network.Truncated ? " Planning network truncated." : "") +
                " Inspect surfaces before accepting.";
            if (automatic) diagnostic = "Selected destination node " + selected + ". " + diagnostic;
            destination = selected;
            _navigationPreviewLocations = locations;
            _navigationPreviewAutomatic = automatic;
            NavigationPreviewStatus = diagnostic;
            NavigationPreview = preview;
            if (automatic && fresh.TryGetNode(from,out _,out var initialLocation))
                RememberNavigationOrigin(initialLocation);
            return true;
        }

        static bool SamePreviewNode(CityPedestrianGraph snapshot,CityPedestrianGraph fresh,int node) =>
            snapshot.TryGetNode(node,out var a,out var first) &&
            fresh.TryGetNode(node,out var b,out var second) && a.Equals(b) && first == second;

        // Explicit editor query: rebuild the conservative obstacle snapshot
        // on demand. No audit work in the live animation loop.
        public bool TryAuditNavigationPreview(out PedestrianConnectorIssue[] issues)
        {
            issues = Array.Empty<PedestrianConnectorIssue>();
            var preview = NavigationPreview;
            if (!Application.isPlaying || preview == null || preview.Root == null ||
                !TryCollectPedestrianObstacles(out var obstacles) ||
                !CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _))
                return false;
            return CityPedestrianConnectorAudit.TryAuditRoute(preview.CopyRoutePoints(),
                obstacles,_relief.Height,out issues);
        }

        // Explicit reverse handoff; stop/scene teardown remain unconditional.
        // Only a unique open original pedestrian lane with an exact pose
        // match and fresh conservative clearance can receive the adopted root.
        public string NavigationReturnStatus { get; private set; } = "";

        public bool RequestNavigationReturn()
        {
            if (!NavigationPreviewExclusiveProfile || !NavigationPreviewContinuous ||
                NavigationPreview == null || !NavigationPreview.RequestReturnAtArrival()) return false;
            NavigationReturnStatus = "Return queued for the next arrival (up to three route versions).";
            return true;
        }

        public void CancelNavigationReturn()
        {
            NavigationPreview?.CancelQueuedReturn();
            NavigationReturnStatus = "Queued return cancelled.";
        }

        public bool TryReturnAdoptedProfile(out string diagnostic)
        {
            diagnostic = "Return requires an adopted local profile avatar.";
            var preview = NavigationPreview;
            var game = _navigationPreviewGame;
            if (!Application.isPlaying || !ShowPeople || Ui.ReducedMotion ||
                game == null || _profileWalkerSeat < 0 || !NavigationPreviewExclusiveProfile ||
                preview == null || !preview.IsAdopted || preview.Root == null ||
                _profileWalker != null || _profileRoute != null) return false;
            var position = preview.Root.transform.position;
            var heading = preview.Root.transform.rotation;
            Walker candidate = null;
            float run = 0f;
            foreach (var lane in _walkers)
            {
                if (lane.Go == null || !game.IsLocationOpen(lane.Location) ||
                    !CityPedestrianAvatarPreview.TryResolveLanePhase(lane.A,lane.B,position,heading,
                        lane.OnPad ? (Func<float,float,float>)null : (x,z)=>Relief.At(x,z),out var phase)) continue;
                if (candidate != null)
                { diagnostic = "Return ambiguous: multiple matching lanes."; return false; }
                candidate = lane;
                run = phase;
            }
            diagnostic = "Return requires an exact position on an open original lane.";
            if (candidate == null) return false;
            var renderer = candidate.Go.GetComponent<Renderer>();
            if (renderer == null) return false;
            var a = candidate.A; var b = candidate.B;
            if (!candidate.OnPad)
            {
                a.y = Relief.At(a.x,a.z);
                b.y = Relief.At(b.x,b.z);
            }
            diagnostic = "Return lane geometry unavailable or blocked.";
            if (!TryCollectPedestrianObstacles(out var obstacles) ||
                !CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _) ||
                CityPedestrianConnectorAudit.Evaluate(a,b,obstacles,_relief.Height) != PedestrianConnectorIssue.None)
                return false;
            if (!preview.TryDetachAdoptedWalker(position,out var existing)) return false;
            StopNavigationPreview();
            _profileWalker = existing;
            _profileWalkerAttempted = true;
            _profileRoute = candidate;
            _profilePadRoute = null; // Return to the exact original lane, not a new loop.
            _walkLocationName = game.Map.LocationName(candidate.Location);
            _walkPlayback.Start(_lastPeopleTime);
            _profileReturnRun = run;
            _replacedWalkerRenderer = renderer;
            renderer.enabled = false;
            WalkRouteVersion++;
            diagnostic = "Returned the same avatar to its exact original lane position.";
            NavigationReturnStatus = diagnostic;
            return true;
        }

        // Only a captured painted crossing can be previewed, with traffic off.
        // No arbitrary road exemptions and no connection to the general graph.
        public bool TryStartCrosswalkPreview(CityPedestrianCrosswalk crossing)
        {
            StopNavigationPreview();
            var game = _navigationPreviewGame;
            if (!Application.isPlaying || game == null || _walkerAppearance == null ||
                !ShowPeople || ShowTraffic || Ui.ReducedMotion || _peopleRoot == null ||
                crossing == null || !crossing.HasUniqueRoad || _pedestrianCrosswalkOverflow ||
                !_pedestrianCrosswalks.Contains(crossing) ||
                !game.IsLocationOpen(crossing.Location) || !game.IsLocationOpen(crossing.RoadTarget) ||
                !TryCollectPedestrianObstacles(out var obstacles,crossing) ||
                !CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _) ||
                !crossing.TryPlan(obstacles,_relief.Height,out var points) ||
                !CityPedestrianRoutePlayback.TryCreate(points,CityPedestrianRoutePlayback.DefaultSpeed,
                    _lastPeopleTime,out var playback) ||
                !CityPedestrianAvatarPreview.TryCreate(_walkerAppearance,_peopleRoot.transform,playback,
                    _lastPeopleTime,_camera,out var preview)) return false;
            _navigationPreviewLocations = new[]{crossing.Location,crossing.RoadTarget};
            _navigationCrosswalkPreview = true;
            NavigationPreview = preview;
            return true;
        }

        public void StopNavigationPreview()
        {
            NavigationPreview?.Dispose();
            NavigationPreview = null;
            _navigationPreviewLocations = null;
            _navigationCrosswalkPreview = false;
            _navigationPreviewAutomatic = false;
            NavigationPreviewContinuous = false;
            NavigationPreviewObservationEnabled = false;
            NavigationPreviewExclusiveProfile = false;
            _navigationRecentLocations.Clear();
            _navigationReplanSamples.Clear();
            LastNavigationReplanSample = null;
            NavigationReplanAttempts = NavigationReplanSuccesses = 0;
            NavigationLastReplanMilliseconds = NavigationPeakReplanMilliseconds = 0d;
            NavigationPreviewStatus = "";
            NavigationReturnStatus = "";
        }

        // Only automatic diagnostic journeys can be replanned. A failed
        // attempt leaves the avatar stationary, and is never retried per frame.
        public bool TryReplanNavigationPreview()
        {
            if (_navigationCrosswalkPreview) return false;
            var preview = NavigationPreview;
            var game = _navigationPreviewGame;
            if (!Application.isPlaying || !_navigationPreviewAutomatic || preview == null ||
                !preview.Blocked || preview.Root == null || !ShowPeople || Ui.ReducedMotion ||
                game == null) return false;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            NavigationReplanAttempts++;
            var sample = new NavigationReplanSample
            {
                attempt = NavigationReplanAttempts, routeVersion = preview.RouteVersion
            };
            try
            {
                sample.success = TryReplanNavigationPreviewCore(preview,game,sample);
                if (sample.success) NavigationReplanSuccesses++;
                return sample.success;
            }
            finally
            {
                NavigationLastReplanMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp()-started)
                    * 1000d / System.Diagnostics.Stopwatch.Frequency;
                NavigationPeakReplanMilliseconds = Math.Max(NavigationPeakReplanMilliseconds,
                    NavigationLastReplanMilliseconds);
                sample.totalMs = NavigationLastReplanMilliseconds;
                sample.status = NavigationPreviewStatus;
                if (_navigationReplanSamples.Count >= MaxNavigationReplanSamples)
                    _navigationReplanSamples.Dequeue();
                _navigationReplanSamples.Enqueue(sample);
                LastNavigationReplanSample = sample;
            }
        }

        bool TryReplanNavigationPreviewCore(CityPedestrianAvatarPreview preview,Game game,
            NavigationReplanSample sample)
        {
            long phaseStart = System.Diagnostics.Stopwatch.GetTimestamp();
            double ElapsedPhase()
            {
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                double elapsed = (now-phaseStart)*1000d/System.Diagnostics.Stopwatch.Frequency;
                phaseStart = now;
                return elapsed;
            }

            var position = preview.Root.transform.position;
            bool interior = preview.TryGetRecoverySegment(out var edgeA,out var edgeB);
            sample.interiorRecovery = interior;
            bool graphAvailable = TryBuildPedestrianGraph(game,out var fresh);
            sample.graphMs = ElapsedPhase();
            if (!graphAvailable)
            {
                NavigationPreviewStatus = "Blocked: fresh pedestrian graph unavailable.";
                return false;
            }
            sample.originalNodes = fresh.NodeCount;
            int origin = -1;
            if (!interior && !fresh.TryFindUniqueEndpoint(position,out origin))
            {
                NavigationPreviewStatus = "Blocked: no unique current endpoint; no snapping.";
                return false;
            }
            phaseStart = System.Diagnostics.Stopwatch.GetTimestamp();
            bool obstaclesAvailable = TryCollectPedestrianObstacles(out var obstacles) &&
                CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _);
            sample.obstaclesMs = ElapsedPhase();
            if (!obstaclesAvailable)
            {
                NavigationPreviewStatus = "Blocked: fresh obstacles unavailable.";
                return false;
            }
            sample.obstacleCount = obstacles.Count;
            bool networkAvailable = CityPedestrianNetwork.TryBuild(fresh,obstacles,_relief.Height,out var network);
            sample.networkMs = ElapsedPhase();
            if (!networkAvailable)
            {
                NavigationPreviewStatus = "Blocked: fresh network unavailable.";
                return false;
            }
            sample.networkNodes = network.NodeCount;
            sample.networkEdges = network.EdgeCount;
            sample.truncated = network.Truncated;
            if (!interior && fresh.TryGetNode(origin,out _,out var currentLocation))
                RememberNavigationOrigin(currentLocation);
            CityPedestrianRoutePlayback playback;
            string[] locations;
            int destination;
            CityPedestrianGraph.ClearanceRouteStatus result;
            bool found = interior
                ? network.TryCreateRecoveryPreviewPlayback(position,edgeA,edgeB,game.IsLocationOpen,
                    obstacles,_relief.Height,_lastPeopleTime,out playback,out locations,out destination,out result)
                : network.TryCreateDestinationPreviewPlayback(origin,game.IsLocationOpen,obstacles,
                    _relief.Height,_lastPeopleTime,out playback,out locations,out destination,out result,
                    NavigationPreviewContinuous ? _navigationRecentLocations : null);
            sample.searchMs = ElapsedPhase();
            if (!found)
            {
                NavigationPreviewStatus = "Blocked: " + result +
                    (network.Truncated ? " (planning network truncated)." : ".");
                return false;
            }
            bool replaced = preview.TryReplaceRoute(playback,_lastPeopleTime);
            sample.handoffMs = ElapsedPhase();
            if (!replaced)
            {
                NavigationPreviewStatus = "Blocked: route does not start at current position.";
                return false;
            }
            _navigationPreviewLocations = locations;
            NavigationPreviewStatus = (interior ? "Recovering to current snapshot node " :
                "Replanned to current snapshot node ") + destination +
                (network.Truncated ? " (planning network truncated)." : ".") +
                " Inspect surfaces before accepting.";
            return true;
        }

        void SyncNavigationPreview(Game game,float time)
        {
            var preview = NavigationPreview;
            if (preview == null) return;
            if ((_navigationCrosswalkPreview && ShowTraffic) || !ShowPeople || Ui.ReducedMotion || _navigationPreviewLocations == null)
            { StopNavigationPreview(); return; }
            bool available = true;
            foreach (string location in _navigationPreviewLocations)
                if (!game.IsLocationOpen(location)) { available = false; break; }
            if (!available && _navigationPreviewAutomatic && !preview.Blocked)
            {
                preview.Block();
                TryReplanNavigationPreview();
            }
            if (!preview.Tick(time,available || _navigationPreviewAutomatic,_camera))
            { StopNavigationPreview(); return; }
            // A queued return gets priority over the next autonomous leg.
            // Failed candidates do not stop the journey or trigger per-frame
            // geometry rebuilds; the request has a bounded arrival budget.
            if (available && preview.TryConsumeReturnAtArrival())
            {
                if (TryReturnAdoptedProfile(out var diagnostic)) return;
                NavigationReturnStatus = diagnostic +
                    (preview.QueuedReturnAttemptsRemaining > 0
                        ? " Waiting for another arrival."
                        : " Queued return exhausted; autonomous mode retained.");
            }
            // Only once after a completed dwell; failed continuation stays
            // blocked until an explicit retry. No route search every frame.
            if (NavigationPreviewContinuous && preview.ReadyForNextDestination)
            {
                preview.Block();
                TryReplanNavigationPreview();
            }
            if (preview.Blocked && preview.QueuedReturnAttemptsRemaining > 0)
            {
                preview.CancelQueuedReturn();
                NavigationReturnStatus = "Queued return cancelled: route blocked.";
            }
        }
#endif

        public void SetProfilePedestrian(ProfileAppearance appearance, int verifiedSeat = -1)
        {
#if UNITY_EDITOR
            StopNavigationPreview();
#endif
            RestoreProfileRoute();
            _profileWalker?.Release();
            _profileWalker = null;
            _profileWalkerAttempted = false;
            _walkerAppearance = appearance;
            _profileWalkerSeat = appearance == null ? -1 : verifiedSeat;
        }

        // Portraits require an actual dressed profile model. Board follow can also
        // target the ordinary pedestrian on this verified local seat's route.
        public GameObject WalkObservationTarget
        {
            get
            {
                if (_profileRoute == null || !ShowPeople || Ui.ReducedMotion) return null;
                var target = _profileWalker != null ? _profileWalker.Root : _profileRoute.Go;
                return target != null && target.activeInHierarchy ? target : null;
            }
        }

        public string WalkLocationId => _profileRoute?.Location;
        public string WalkLocationName => _walkLocationName ?? "";
        public bool WalkLocationOnPad => _profileRoute != null && _profileRoute.OnPad;
        public bool CanChooseNextWalkLocation => WalkObservationTarget != null &&
            _nextWalkLocation != null && _requestedWalkLocation == null;

        // Explicit relocation is queued, then checked against the live game
        // on the next city tick. The old route is retained if it closed.
        public bool TryChooseNextWalkLocation()
        {
            if (!CanChooseNextWalkLocation) return false;
            _requestedWalkLocation = _nextWalkLocation;
            return true;
        }

        public int WalkRouteVersion { get; private set; }
        public bool WalkPaused => _walkPlayback.Paused;
        public bool HasProfileWalker => _profileWalker?.Root != null;

        public bool IsInspectingConstruction => _inspectionId != 0;
        public bool IsApproachingConstruction => IsInspectingConstruction && _inspectionApproaching;

        bool TryInspection(long requiredId, Vector3 feet, out long id, out Quaternion heading,
            bool allowApproach, out Vector3 machine)
        {
            id = 0; heading = Quaternion.identity; machine = default;
            return ShowTraffic && ShowPeople && !Ui.ReducedMotion && _construction != null &&
                _construction.TryInspectionTarget(_profileWalkerSeat, feet, requiredId, allowApproach,
                    out id, out heading, out machine);
        }

        bool TryPlanInspection(Vector3 feet, out long id, out bool approaching, out bool reversed)
        {
            approaching = false; reversed = _walkPlayback.Reversed;
            if (TryInspection(0, feet, out id, out _, false, out _)) return true;
            if (_profileRoute == null || !TryInspection(0, feet, out id, out _, true, out var machine)) return false;
            // Sample half a second along both directions of the current lane.
            float elapsed = _walkPlayback.Elapsed;
            SampleWalk(_profileRoute, true, elapsed + .5f, false, out var forward, out _);
            SampleWalk(_profileRoute, true, elapsed - .5f, true, out var backward, out _);
            approaching = ConstructionFleetPolicy.TryApproachDirection(feet, forward, backward,
                machine, _walkPlayback.Reversed, out reversed);
            if (approaching) return true;
            // Повторный поиск нужен только тогда, когда ближайшая машина недоступна с маршрута.
            approaching = _construction.TryApproachTarget(_profileWalkerSeat, feet, forward, backward,
                _walkPlayback.Reversed, out id, out reversed);
            return approaching;
        }

        public bool CanInspectConstruction => !IsInspectingConstruction && !WalkPaused && WalkObservationTarget != null &&
            TryGetProfilePedestrianPosition(out var feet) && TryPlanInspection(feet, out _, out _, out _);

        public bool AutomaticInspectionEnabled => _inspectionSchedule.Enabled;

        public bool CanEnableAutomaticInspection => _profileWalkerSeat >= 0 && ShowTraffic &&
            !WalkPaused && !IsInspectingConstruction && WalkObservationTarget != null &&
            TryGetProfilePedestrianPosition(out _);

        public bool SetAutomaticInspection(bool enabled)
        {
            if (!enabled)
            {
                bool wasEnabled = _inspectionSchedule.Enabled;
                _inspectionSchedule.Disable();
                if (wasEnabled) EndConstructionInspection();
                return true;
            }
            return CanEnableAutomaticInspection && _inspectionSchedule.Enable(_lastPeopleTime);
        }

        public bool TryBeginConstructionInspection()
        {
            // An explicit command supersedes autonomy, even if the target
            // has become unavailable since the button was displayed.
            SetAutomaticInspection(false);
            if (IsInspectingConstruction || WalkPaused || WalkObservationTarget == null ||
                !TryGetProfilePedestrianPosition(out var feet) ||
                !TryPlanInspection(feet, out var id, out var approaching, out var reversed)) return false;
            BeginInspection(id, approaching, reversed);
            return true;
        }

        void BeginInspection(long id, bool approaching, bool reversed)
        {
            _inspectionId = id;
            _inspectionApproaching = approaching;
            _inspectionPriorReverse = _walkPlayback.Reversed;
            _inspectionApproachStart = _inspectionPoseStart = _lastPeopleTime;
            _walkPlayback.Reversed = reversed;
            _walkPlayback.Paused = !approaching;
        }

        public void EndConstructionInspection()
        {
            if (_inspectionId == 0) return;
            _inspectionId = 0;
            _inspectionApproaching = false;
            _walkPlayback.Reversed = _inspectionPriorReverse;
            _walkPlayback.Paused = false;
            _inspectionSchedule.Finished(_lastPeopleTime);
        }

        public void CancelConstructionInspection()
        {
            SetAutomaticInspection(false);
            EndConstructionInspection();
        }

        public void ToggleWalkPause()
        {
            if (WalkObservationTarget == null) return;
            bool wasInspecting = IsInspectingConstruction;
            SetAutomaticInspection(false);
            if (wasInspecting) EndConstructionInspection();
            else _walkPlayback.Paused = !_walkPlayback.Paused;
        }

        public void ReverseWalk()
        {
            if (WalkObservationTarget == null) return;
            CancelConstructionInspection();
            _walkPlayback.Reversed = !_walkPlayback.Reversed;
        }

        public void ResumeAutomaticWalk()
        {
            CancelConstructionInspection();
            _walkPlayback.ResumeForward();
        }

        public bool TryGetProfilePedestrianPosition(out Vector3 position)
        {
            position = default;
            if (_profileRoute == null || _profileWalker?.Root == null ||
                !_profileWalker.Root.activeInHierarchy) return false;
            position = _profileWalker.Root.transform.position;
            return true;
        }

        void RestoreProfileRoute()
        {
            if (_replacedWalkerRenderer != null) _replacedWalkerRenderer.enabled = true;
            _replacedWalkerRenderer = null;
            _profileRoute = null;
            _profilePadRoute = null;
#if UNITY_EDITOR
            _profileReturnRun = null;
#endif
            _nextWalkLocation = _requestedWalkLocation = _walkLocationName = null;
            ResumeAutomaticWalk();
            _profileWalker?.Hide();
        }

        /// <summary>
        /// Пешеходы: у каждого павильона станции двое-трое ходят вдоль входа, у хабов — по полдюжины перед
        /// главным зданием. Станции закрытых районов — без людей. time — время партии в секундах.
        /// </summary>
        public void SyncPeople(Game game, float time)
        {
            if (_root == null || game == null || float.IsNaN(time) || float.IsInfinity(time)) return;
            _lastPeopleTime = time;
#if UNITY_EDITOR
            if (!ReferenceEquals(_navigationPreviewGame,game)) StopNavigationPreview();
            _navigationPreviewGame = game;
            if (!ShowPeople || Ui.ReducedMotion || _walkersHubCount != _hubSpots.Count) StopNavigationPreview();
#endif
            if (!ShowTraffic || Ui.ReducedMotion) SetAutomaticInspection(false);
            if (_peopleRoot == null)
            {
                _peopleRoot = new GameObject("People");
                _peopleRoot.transform.SetParent(_root.transform, false);
            }
            if (_peopleRoot.activeSelf != ShowPeople) _peopleRoot.SetActive(ShowPeople);
            if (!ShowPeople) { RestoreProfileRoute(); return; }
            if (_walkersHubCount != _hubSpots.Count)
            {
                RestoreProfileRoute();
                foreach (var walker in _walkers) if (walker.Go != null) Destroy(walker.Go);
                _walkers.Clear();
                BuildWalkers();
                _walkersHubCount = _hubSpots.Count;
            }
#if UNITY_EDITOR
            if (NavigationPreviewExclusiveProfile)
            {
                // Already released by the opt-in; do not bind another dressed
                // avatar while the diagnostic profile representation is active.
            }
            else
#endif
            if (_walkerAppearance != null && !Ui.ReducedMotion)
            {
                if (_profileRoute != null && (_profileRoute.Go == null ||
                    (_profileWalker != null && _profileWalker.Root == null) ||
                    !game.IsLocationOpen(_profileRoute.Location))) RestoreProfileRoute();
                if (_profileWalker != null && _profileWalker.Root == null)
                {
                    _profileWalker = null;
                    _profileWalkerAttempted = false;
                }
                string requested = _requestedWalkLocation;
                _requestedWalkLocation = null;
                if (requested != null && _profileRoute != null && requested != _profileRoute.Location)
                {
                    var requestedRoute = FindWalkRoute(game, requested);
                    if (requestedRoute != null)
                    {
                        CloseCharacterCloseup();
                        RestoreProfileRoute();
                        BindWalkRoute(requestedRoute, game, time);
                    }
                }
                if (_profileRoute == null)
                {
                    // Preserve the original default preference: hub, then station.
                    var candidate = FindWalkRoute(game, null);
                    if (candidate != null) BindWalkRoute(candidate, game, time);
                }
            }
            else RestoreProfileRoute();
            string firstLocation = null, afterLocation = null;
            var batch = new WalkLocationBatch();
            bool open = false;
            foreach (var walker in _walkers)
            {
                if (walker.Go == null) continue;
                bool changed = batch.Changed(walker.Location);
                if (changed) open = game.IsLocationOpen(walker.Location);
                if (walker.Go.activeSelf != open) walker.Go.SetActive(open);
                if (!open)
                {
                    walker.LastAmbientTime = null;
                    continue;
                }
                if (changed) CityWalkLocations.Consider(WalkLocationId, walker.Location, ref firstLocation, ref afterLocation);
                bool selected = walker == _profileRoute;
                if (selected)
                {
                    walker.LastAmbientTime = null;
                    _walkPlayback.Advance(time);
                }
                else
                {
                    if (walker.LastAmbientTime == time) continue;
                    walker.LastAmbientTime = time;
                }
                SampleWalk(walker, selected, selected ? _walkPlayback.Elapsed : time,
                    selected && _walkPlayback.Reversed, out var position, out var rotation);
                if (!selected || _profileWalker == null)
                {
                    walker.Body.SetPositionAndRotation(position, rotation);
                    continue;
                }

                // Opt-in auto mode scans at bounded cadence while walking.
                // Begin at this frame's sampled position, not the previous
                // transform; reuse the same validation as manual inspection.
                if (AutomaticInspectionEnabled && !IsInspectingConstruction && !WalkPaused &&
                    _inspectionSchedule.ShouldScan(time) &&
                    TryPlanInspection(position, out var autoId, out var autoApproach, out var autoReverse) &&
                    _inspectionSchedule.TryAccept(autoId, time))
                {
                    BeginInspection(autoId, autoApproach, autoReverse);
                    SampleWalk(walker, true, _walkPlayback.Elapsed, _walkPlayback.Reversed, out position, out rotation);
                }

                // Keep the sampled route position. Face the exact active
                // construction only while it remains eligible; never teleport.
                if (IsInspectingConstruction)
                {
                    if (TryInspection(_inspectionId, position, out _, out var look, false, out _))
                    {
                        if (_inspectionApproaching || time < _inspectionPoseStart) _inspectionPoseStart = time;
                        _inspectionApproaching = false;
                        _walkPlayback.Paused = true;
                        rotation = look;
                    }
                    else if (!_inspectionApproaching ||
                        time < _inspectionApproachStart || time - _inspectionApproachStart >= ConstructionFleetPolicy.ApproachSeconds ||
                        !TryInspection(_inspectionId, position, out _, out _, true, out _))
                    {
                        EndConstructionInspection();
                        SampleWalk(walker, true, _walkPlayback.Elapsed, _walkPlayback.Reversed, out position, out rotation);
                    }
                }
                bool closeup = _characterCloseupCamera != null && _characterCloseupCamera.enabled;
                bool inspecting = IsInspectingConstruction && !IsApproachingConstruction && WalkPaused;
                var mode = inspecting ? ProfileAvatarMotionMode.Inspect :
                    WalkPaused ? ProfileAvatarMotionMode.Idle : ProfileAvatarMotionMode.Walk;
                rotation = _walkPlayback.Facing(rotation, time, inspecting, Ui.ReducedMotion);
                float phase = inspecting ? (time - _inspectionPoseStart) * .65f :
                    mode == ProfileAvatarMotionMode.Idle ? time :
                    _profilePadRoute != null ? _walkPlayback.MovingSeconds :
                    (_walkPlayback.StartTime + _walkPlayback.MovingSeconds) * 1.1f;
                if (!_profileWalker.SetPose(position, rotation, phase, _camera, closeup, mode))
                {
                    walker.Body.SetPositionAndRotation(position, rotation);
                    RestoreProfileRoute();
                    _profileWalker.Release();
                    _profileWalker = null;
                    _profileWalkerAttempted = true;
                    CloseCharacterCloseup();
                }
#if UNITY_EDITOR
                else _profileWalker.RecordPerformanceRoute();
#endif
            }
            _nextWalkLocation = _profileRoute == null ? null : afterLocation ?? firstLocation;
#if UNITY_EDITOR
            SyncNavigationPreview(game,time);
#endif
        }

        Walker FindWalkRoute(Game game, string requested)
        {
            Walker candidate = null;
            foreach (var walker in _walkers)
            {
                if (walker.Go == null || (requested != null && walker.Location != requested) ||
                    !game.IsLocationOpen(walker.Location)) continue;
                if (candidate == null || (!candidate.OnPad && walker.OnPad)) candidate = walker;
                if (candidate.OnPad) break;
            }
            return candidate;
        }

        void BindWalkRoute(Walker candidate, Game game, float time)
        {
            if (!_profileWalkerAttempted)
            {
                _profileWalkerAttempted = true;
                _profileWalker = CityProfileWalker.TryCreate(_walkerAppearance, _peopleRoot.transform);
            }
            WalkRouteVersion++;
            _profileRoute = candidate;
            _walkLocationName = game.Map.LocationName(candidate.Location);
            _walkPlayback.Start(time);
            if (_profileWalker == null) return;
            if (candidate.OnPad)
                foreach (var other in _walkers)
                {
                    if (other == candidate || !other.OnPad || other.Location != candidate.Location || other.Go == null) continue;
                    _profilePadRoute = ProfilePadRoute.TryCreate(candidate.A, candidate.B, other.A, other.B);
                    if (_profilePadRoute != null) break;
                }
            _replacedWalkerRenderer = candidate.Go.GetComponent<Renderer>();
            if (_replacedWalkerRenderer != null) _replacedWalkerRenderer.enabled = false;
        }

        void SampleWalk(Walker walker, bool selected, float elapsedOrTime, bool reversed,
            out Vector3 position, out Quaternion rotation)
        {
            if (selected && _profilePadRoute != null &&
                _profilePadRoute.TrySample(elapsedOrTime * ProfilePadRoute.Speed, out position, out rotation, reversed)) return;
            float routeTime = selected ? _walkPlayback.StartTime + elapsedOrTime : elapsedOrTime;
            float run = routeTime * walker.Speed + walker.Phase;
#if UNITY_EDITOR
            if (selected && _profileReturnRun.HasValue)
                run = _profileReturnRun.Value + elapsedOrTime * walker.Speed;
#endif
            float progress = WalkProgress(run, reversed, out bool towardB);
            position = Vector3.Lerp(walker.A, walker.B, progress);
            if (!walker.OnPad) position.y = Relief.At(position.x, position.z);
            rotation = towardB ? walker.TowardB : walker.TowardA;
        }

        // Diagnostic snapshot, built only on demand. Existing station lanes
        // remain disconnected; approved hub-pad loops get explicit end links.
        public bool TryBuildPedestrianGraph(Game game, out CityPedestrianGraph graph)
        {
            graph = null;
            if (game == null || _peopleRoot == null || !ShowPeople) return false;
            var next = new CityPedestrianGraph();
            var laneNodes = new Dictionary<Walker, (int a, int b)>();
            foreach (var walker in _walkers)
            {
                if (walker.Go == null || !game.IsLocationOpen(walker.Location)) continue;
                var a = walker.A; var b = walker.B;
                if (!walker.OnPad)
                {
                    a.y = Relief.At(a.x, a.z);
                    b.y = Relief.At(b.x, b.z);
                }
                if (!next.TryAddLane(walker.Location, a, b, out var start, out var end)) return false;
                laneNodes.Add(walker, (start, end));
            }
            foreach (var pair in laneNodes)
            {
                var lane = pair.Key;
                if (!lane.OnPad) continue;
                foreach (var other in laneNodes)
                {
                    if (other.Value.a <= pair.Value.a || !other.Key.OnPad ||
                        other.Key.Location != lane.Location) continue;
                    if (ProfilePadRoute.TryCreate(lane.A, lane.B, other.Key.A, other.Key.B) == null) continue;
                    if (!next.TryConnect(pair.Value.a, other.Value.a) ||
                        !next.TryConnect(pair.Value.b, other.Value.b)) return false;
                }
            }
            if (next.NodeCount == 0) return false;
            graph = next;
            return true;
        }

        /// <summary>On-demand candidate diagnostics only; never connects the live
        /// pedestrian graph or changes movement. Planned geometry is conservative,
        /// not a complete mesh/prop/sidewalk clearance test.</summary>
        public bool TryAuditPedestrianConnections(Game game, out CityPedestrianConnectorAudit audit)
        {
            audit = null;
            if (!TryBuildPedestrianGraph(game, out var graph) ||
                !TryCollectPedestrianObstacles(out var obstacles)) return false;
            return CityPedestrianConnectorAudit.TryBuildWithPrefabBounds(graph,obstacles,
                _pedestrianPrefabs,_relief.Height,out audit);
        }

        // Build a separate planning network from the same current scene
        // geometry. Existing live walk routes and their state are unchanged.
        public bool TryBuildPedestrianNetwork(Game game, out CityPedestrianNetwork network)
        {
            network = null;
            if (!TryBuildPedestrianGraph(game,out var graph) ||
                !TryCollectPedestrianObstacles(out var obstacles) ||
                !CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _)) return false;
            return CityPedestrianNetwork.TryBuild(graph,obstacles,_relief.Height,out network);
        }

        // Explicit query of one inter-location pair in the current snapshot.
        // No changes to the existing graph or the moving avatar.
        public bool TryPlanPedestrianConnector(Game game, int from, int to, out Vector3[] path)
        {
            path = Array.Empty<Vector3>();
            if (!TryBuildPedestrianGraph(game,out var graph) ||
                !graph.TryGetNode(from,out var a,out var first) ||
                !graph.TryGetNode(to,out var b,out var second) || first == second ||
                !TryCollectPedestrianObstacles(out var obstacles) ||
                !CityPedestrianConnectorAudit.TryAppendPrefabBounds(_pedestrianPrefabs,obstacles,out _)) return false;
            return CityPedestrianDetourPlanner.TryPlan(a,b,obstacles,_relief.Height,out path);
        }

        bool TryCollectPedestrianObstacles(out List<CityPedestrianConnectorAudit.Obstacle> obstacles,
            CityPedestrianCrosswalk crossing = null)
        {
            obstacles = null;
            if (_pedestrianPlannedBuildings == null || _relief == null || _pedestrianPrefabOverflow) return false;
            obstacles = new List<CityPedestrianConnectorAudit.Obstacle>();
            Vector2 Flat(Vector3 p) => new Vector2(p.x,p.z);
            int omittedRoads = 0;
            foreach (var road in _map.Roads)
            {
                var a = _map.GetLocation(road.A); var b = _map.GetLocation(road.B);
                if (a == null || b == null) return false;
                if (crossing != null && crossing.MatchesRoad(road.A,road.B))
                { omittedRoads++; continue; }
                obstacles.Add(CityPedestrianConnectorAudit.Obstacle.Corridor(
                    HubPlacement.World(a.X,a.Y),HubPlacement.World(b.X,b.Y),RoadWidth/2f,PedestrianConnectorIssue.Road));
            }
            if (crossing != null && omittedRoads != 1) return false;
            foreach (var location in _map.Locations)
            {
                if (crossing != null && location.Id == crossing.Location) continue;
                var center = HubPlacement.World(location.X,location.Y);
                obstacles.Add(CityPedestrianConnectorAudit.Obstacle.Corridor(center,center,
                    BoardLayout.JunctionArm,PedestrianConnectorIssue.Road));
            }
            foreach (var line in _riverLines)
                for (int i = 0; i+1 < line.Count; i++)
                    obstacles.Add(CityPedestrianConnectorAudit.Obstacle.Corridor(Flat(line[i]),Flat(line[i+1]),
                        RiverBankHalfWidth,PedestrianConnectorIssue.Water));
            foreach (var building in _pedestrianPlannedBuildings)
                obstacles.Add(CityPedestrianConnectorAudit.Obstacle.Footprint(Flat(CityPlanner.ToFlatWorld(building.Center)),
                    new Vector2(building.Width,building.Depth)/(2f*CityPlanner.PixelsPerUnit),
                    building.Angle,PedestrianConnectorIssue.Building));
            foreach (var (_, at, turn) in _stopSpots)
                obstacles.Add(CityPedestrianConnectorAudit.Obstacle.Footprint(Flat(at),new Vector2(.04f,.018f),
                    turn.eulerAngles.y,PedestrianConnectorIssue.Station));
            // Until the exact hub entrance geometry is authored, conservatively
            // exclude its entire footprint (including connectors starting on it).
            foreach (var pair in _hubSpots)
            {
                var (origin,turn) = pair.Value;
                var center = origin + turn * new Vector3(0f,0f,(HubPlacement.ZMin+HubPlacement.ZMax)*.5f);
                obstacles.Add(CityPedestrianConnectorAudit.Obstacle.Footprint(Flat(center),
                    new Vector2(HubPlacement.HalfX,(HubPlacement.ZMax-HubPlacement.ZMin)*.5f),
                    turn.eulerAngles.y,PedestrianConnectorIssue.Hub));
            }
            return obstacles.Count <= CityPedestrianConnectorAudit.MaxObstacles;
        }

        void BuildWalkers()
        {
            EnsurePersonMeshes();
            int seed = 1;
            void Add(string location, Vector3 a, Vector3 b, bool onPad)
            {
                var random = new System.Random(seed++ * 7919);
                var go = new GameObject("Walker");
                go.transform.SetParent(_peopleRoot.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _personMeshes[random.Next(_personMeshes.Length)];
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _buildings;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                _walkers.Add(new Walker(a, b)
                {
                    Go = go, Body = go.transform, Location = location, OnPad = onPad,
                    Phase = (float)random.NextDouble() * 2f,
                    Speed = 0.05f + (float)random.NextDouble() * 0.05f
                });
            }
            foreach (var (location, at, turn) in _stopSpots)
            {
                int count = 2 + Mathf.Abs(location.GetHashCode()) % 2;
                for (int i = 0; i < count; i++)
                {
                    // Вдоль входа павильона (вход — −Z), на разном удалении от него.
                    float z = -0.02f - i * 0.006f;
                    Add(location, at + turn * new Vector3(-0.028f, 0f, z), at + turn * new Vector3(0.028f, 0f, z), false);
                }
            }
            foreach (var pair in _hubSpots)
            {
                var (origin, turn) = pair.Value;
                for (int i = 0; i < 6; i++)
                {
                    float z = -0.068f - (i % 3) * 0.008f, x0 = -0.065f + (i / 3) * 0.02f;
                    Add(pair.Key, origin + turn * new Vector3(x0, 0.0035f, z), origin + turn * new Vector3(x0 + 0.09f, 0.0035f, z), true);
                }
            }
        }

        /// <summary>Человечек 1,1 см: туловище цвета одежды, голова. Шесть вариантов одежды.</summary>
        void EnsurePersonMeshes()
        {
            if (_personMeshes != null) return;
            var clothes = new[] { CityAtlas.RoofRed, CityAtlas.RoofDark, CityAtlas.RoofLight, CityAtlas.RoofCopper, CityAtlas.RoofBrown, CityAtlas.RoofMetal };
            var skin = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofBrown);
            var legs = CityAtlas.Solid(CityAtlas.Row.Roof, CityAtlas.RoofBlack);
            _personMeshes = new Mesh[clothes.Length];
            for (int i = 0; i < clothes.Length; i++)
            {
                var cloth = CityAtlas.Solid(CityAtlas.Row.Roof, clothes[i]);
                var b = new MeshBuilder();
                b.Box(0f, 0f, 0.0026f, 0.0016f, 0f, 0.0045f, legs, legs);
                b.Prism(0f, 0f, 0.0017f, 0.0045f, 0.0045f, 6, cloth, cloth);
                b.Blob(new Vector3(0f, 0.0104f, 0f), 0.0014f, 0.0014f, skin);
                _personMeshes[i] = b.ToMesh("City3D Person " + i);
                _owned.Add(_personMeshes[i]);
            }
        }

        /// <summary>Очистить живые объекты (вызывается из Dispose вместе со сценой).</summary>
        void ClearLife()
        {
#if UNITY_EDITOR
            StopNavigationPreview();
            _navigationPreviewGame = null;
#endif
            SetProfilePedestrian(null);
            _stopSpots.Clear();
            _hubSpots.Clear();
            _pedestrianPlannedBuildings = null;
            _pedestrianPrefabs.Clear();
            _pedestrianPrefabOverflow = false;
            _pedestrianCrosswalks.Clear();
            _pedestrianCrosswalkOverflow = false;
            _walkers.Clear();
            _walkersHubCount = -1;
            _personMeshes = null;
            _peopleRoot = null;
            _curbs.Clear();
            _ownerMaterials.Clear();
            _cars.Clear();
            _truckViews.Clear();
            _carRoot = null;
            _carMeshes = null;
            _busMesh = null;
            _cargoMesh = _cabMesh = _trailerMesh = null;
        }
    }
}
