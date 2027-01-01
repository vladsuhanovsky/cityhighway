using System;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    // One manually started, read-only request. The kit label goes in the probe body,
    // never in a gameplay header. No profile, guest credential or Steam ticket is read.
    internal sealed class StageProbe : IDisposable
    {
        [Serializable]
        sealed class Result
        {
            public int protocol = -1;
            public string service = "", database = "", release = "";
            public bool ready = false;
        }

        readonly string _service, _expected;
        UnityWebRequest _web;
        double _deadline;
        internal string Code { get; private set; }

        internal StageProbe(string service, string expected)
        {
            _service = service;
            _expected = expected;
        }

        internal static UnityWebRequest Request(string origin, string key, string marker, string service)
        {
            if (!GameIdentity.LowerHex(marker, 32) || (service != "player-sync" && service != "social") ||
                !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.GetLeftPart(UriPartial.Authority) != origin || uri.UserInfo.Length != 0 ||
                string.IsNullOrEmpty(key) || !key.StartsWith("sb_publishable_", StringComparison.Ordinal))
                throw new ArgumentException("Invalid staging configuration");
            var body = "{\"action\":\"stage_check\",\"stage\":\"" + marker + "\"}";
            var web = new UnityWebRequest(origin + "/functions/v1/" + service, UnityWebRequest.kHttpVerbPOST);
            try
            {
                web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                web.downloadHandler = new DownloadHandlerBuffer();
                web.redirectLimit = 0;
                web.timeout = 8;
                web.SetRequestHeader("Content-Type", "application/json");
                web.SetRequestHeader("apikey", key);
                return web;
            }
            catch { web.Dispose(); throw; }
        }

        internal static string Classify(string service, string expected, long status, string text)
        {
            if (status == 0) return "offline";
            if (status == 401 || status == 403) return "access";
            if (status == 404) return "package";
            if (status == 429) return "limited";
            if (status != 200) return "gateway";
            if (string.IsNullOrEmpty(text) || text.Length > 1024) return "unexpected";
            var result = new Result();
            try { JsonUtility.FromJsonOverwrite(text, result); }
            catch (ArgumentException) { return "unexpected"; }
            if (result.protocol != 2 || result.service != service) return "unexpected";
            if (!result.ready) return result.database == "unchecked" ? "settings" : "unexpected";
            if (result.database == "mismatch") return "binding";
            if (result.database == "unavailable") return "database";
            if (result.database != "match") return "unexpected";
            return GameIdentity.LowerHex(expected, 24) && result.release == expected ? "ok" : "release";
        }

        internal void Start()
        {
            Dispose();
            Code = null;
            if (!GameIdentity.Staging || !GameIdentity.Ready) { Code = "package"; return; }
            try
            {
                _web = Request(CloudProfiles.Url, CloudProfiles.PublishableKey, CloudProfiles.StageId, _service);
                _deadline = Time.realtimeSinceStartupAsDouble + 8;
                _web.SendWebRequest();
            }
            catch { Code = "offline"; Dispose(); }
        }

        internal void Poll()
        {
            if (_web == null) return;
            try
            {
                if (Time.realtimeSinceStartupAsDouble >= _deadline) Code = "timeout";
                else if (!_web.isDone) return;
                else Code = Classify(_service, _expected, _web.responseCode, _web.downloadHandler.text);
            }
            catch { Code = "offline"; }
            Dispose();
        }

        public void Dispose()
        {
            if (_web == null) return;
            var web = _web;
            _web = null;
            try { if (!web.isDone) web.Abort(); }
            finally { web.Dispose(); }
        }

        internal static string Reason(string code, bool en) => code switch
        {
            "ok" => en ? "Ready" : "Доступно",
            "release" => en ? "Different build" : "Другая версия",
            "package" => en ? "Check the kit" : "Проверьте комплект",
            "binding" => en ? "Different database" : "Другая база",
            "settings" => en ? "Check server settings" : "Проверьте настройки службы",
            "database" => en ? "Database unavailable" : "База недоступна",
            "access" => en ? "Access denied" : "Нет доступа",
            "limited" => en ? "Try later" : "Повторите позже",
            "gateway" => en ? "Gateway error" : "Ошибка шлюза",
            "timeout" => en ? "Timed out" : "Время истекло",
            "offline" => en ? "Connection failed" : "Нет соединения",
            _ => en ? "Unexpected response" : "Неожиданный ответ"
        };

        internal static string Report(string build, string sync, string social)
        {
            if (!GameIdentity.LowerHex(build, 24) || sync == null || social == null) return null;
            string Safe(string code) => code switch
            {
                "ok" or "release" or "package" or "binding" or "settings" or "database" or
                "access" or "limited" or "gateway" or "timeout" or "offline" => code,
                _ => "unexpected"
            };
            return $"VT1-{build}-{Safe(sync)}-{Safe(social)}";
        }
    }

    public sealed partial class MenuProfilePage
    {
        internal static VisualElement StageDiagnosticsCard()
        {
            if (!GameIdentity.Staging || !GameIdentity.Ready) return null;
            bool en = IsEnglish;
            var stamp = CloudProfiles.StageBuild.Split('.');
            var sync = new StageProbe("player-sync", stamp[1]);
            var social = new StageProbe("social", stamp[2]);
            var card = Card(14f);
            card.name = "stage-diagnostics";
            card.style.marginTop = 10;
            card.Add(Ui.Text((en ? "Test server" : "Тестовый стенд") + " · " + stamp[0].Substring(0,8), 16, Theme.Gold, true));
            var note = Caption(en ? "Check services and versions without uploading your profile."
                : "Проверка служб и версий без отправки профиля.", 14, Theme.TextDim, 0, 5);
            note.style.whiteSpace = WhiteSpace.Normal;
            card.Add(note);
            var results = Caption("", 14, Theme.Text, 0, 6);
            results.style.whiteSpace = WhiteSpace.Normal;
            card.Add(results);
            var controls = Ui.Row();
            controls.style.flexWrap = Wrap.Wrap;
            controls.style.marginTop = 8;
            card.Add(controls);
            string report = null;
            IVisualElementScheduledItem job = null;
            var copy = Btn(en ? "Copy code" : "Скопировать код", () =>
            {
                if (report == null) return;
                GUIUtility.systemCopyBuffer = report;
                note.text = en ? "Paste the code in Dispatcher → Stage." : "Код скопирован. Вставьте его в диспетчерской на вкладке «Стенд».";
            }, ButtonKind.Secondary, 14);
            copy.name = "gamepad-stage-copy";
            Ui.Show(copy, false);
            UnityEngine.UIElements.Button check = null;
            void Stop()
            {
                job?.Pause();
                job = null;
                sync.Dispose();
                social.Dispose();
            }
            void Poll()
            {
                sync.Poll();
                social.Poll();
                string Status(StageProbe request) => request.Code == null ? "…" : StageProbe.Reason(request.Code, en);
                results.text = (en ? "Profiles" : "Профили") + " · " + Status(sync) + "\n" +
                    (en ? "Matches and clubs" : "Партии и клубы") + " · " + Status(social);
                report = StageProbe.Report(stamp[0], sync.Code, social.Code);
                if (report == null) return;
                Stop();
                check.SetEnabled(true);
                note.text = sync.Code == "ok" && social.Code == "ok"
                    ? (en ? "Both services match this build." : "Обе службы соответствуют сборке.")
                    : (en ? "Compare the code in Dispatcher." : "Сверьте код в диспетчерской.");
                Ui.Show(copy, true);
            }
            check = Btn(en ? "Check services" : "Проверить службы", () =>
            {
                if (job != null || card.panel == null) return;
                report = null;
                Ui.Show(copy, false);
                check.SetEnabled(false);
                note.text = en ? "Checking…" : "Проверяем…";
                sync.Start();
                social.Start();
                job = card.schedule.Execute(Poll).Every(150);
            }, ButtonKind.Secondary, 14);
            check.name = "gamepad-stage-check";
            check.style.marginRight = 6;
            controls.Add(check);
            controls.Add(copy);
            card.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                Stop();
                check.SetEnabled(true);
                Ui.Show(copy, false);
                report = null;
                results.text = "";
                note.text = en ? "Check services again." : "Выполните проверку заново.";
            });
            return card;
        }
    }
}
