using System;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Страница «Сетевая игра»: создать лобби или подключиться (Steam или локальная сеть), затем лобби —
    /// кто за столом, боты, таймер хода и кнопка «Начать» у хоста.
    /// </summary>
    public sealed class MenuOnlinePage
    {
        readonly CityHighwaysApp _app;
        readonly Func<IUgsPlatform> _ugs;
        OnlineConnectionCard _connection;
        string[] _invitationValues = Array.Empty<string>();
        SocialDirectory.Order _roomOrder;
        OpenLobby[] _lastRooms;
        IUgsPlatform _lastProvider;
        readonly GameSetup _setup;
        readonly Action _back;

        readonly VisualElement _connectView;
        readonly VisualElement _lobbyView;
        readonly Label _nameField;
        readonly CitizenPortrait _profilePortrait;
        readonly TextField _addressField;
        readonly Label _status;
        readonly ScrollView _connectScroll;
        readonly VisualElement _notice, _inviteDetails;
        readonly VisualElement _returnArea = Ui.Column();
        VisualElement _joinChoice;
        readonly Button _retry;
        Action _retryConnection;
        readonly VisualElement _friends;
        readonly TextField _codeField;
        readonly VisualElement _openLobbies;
        int _lobbyRequest;
        MenuSearchBar _lobbySearch;
        Button _seatFilter;
        bool _freeOnly;
        int _minimumSeats = 1;
        string _steamQuery = "";
        string _lobbyQuery = "";
        Action _applyLobbyFilters;

        readonly Label _lobbyTitle;
        readonly Label _lobbyHint;
        readonly VisualElement _seatsList;
        readonly VisualElement _seatStrip;
        PixelCitizen _localCitizen;
        readonly VisualElement _hostControls;
        readonly MainMenuView.CityDiagram _diagram;
        readonly System.Collections.Generic.Dictionary<string, CityMap> _maps =
            new System.Collections.Generic.Dictionary<string, CityMap>();
        readonly Label _waitLabel, _rosterSummary, _matchDetails, _startHint, _lobbyError;
        readonly UnityEngine.UIElements.Button _inviteButton;
        readonly UnityEngine.UIElements.Button _addBotButton;
        readonly UnityEngine.UIElements.Button _timerButton;
        readonly UnityEngine.UIElements.Button _startButton;

        NetSession _session;
        int _turnSeconds;

        public VisualElement Root { get; }

        public MenuOnlinePage(CityHighwaysApp app, GameSetup setup, Action back)
            : this(app, setup, back, () => NetPlatforms.Ugs) { }

        internal MenuOnlinePage(CityHighwaysApp app, GameSetup setup, Action back, Func<IUgsPlatform> ugs)
        {
            _ugs = ugs;
            _app = app;
            _setup = setup;
            _back = back;
            _turnSeconds = setup.turnSeconds > 0 ? setup.turnSeconds : 120;

            Root = Ui.Column();
            Root.style.flexGrow = 1f;
            Root.style.minHeight = 0f;
            Root.style.flexShrink = 1f;

            // ------------------------------------------------------------ Подключение
            _connectView = Ui.Column();
            Root.Add(_connectView);
            _connectView.Add(Title(LocalizationService.Get("menu.online.001"), Leave));

            _notice = MenuSkin.Card(10);
            _notice.style.flexDirection = FlexDirection.Row;
            _notice.style.flexWrap = Wrap.Wrap;
            _notice.style.alignItems = Align.Center;
            _notice.style.marginBottom = 8;
            _status = Ui.Text("", 15, Theme.Danger, true);
            _status.name = "online-connection-status";
            _status.enableRichText = false;
            _status.style.flexGrow = 1;
            _status.style.flexShrink = 1;
            _status.style.flexBasis = 260;
            _status.style.whiteSpace = WhiteSpace.Normal;
            _notice.Add(_status);
            _retry = MenuSkin.Button(LocalizationService.Get("menu.online.retry"), () =>
            {
                if (_session == null) _retryConnection?.Invoke();
            }, ButtonKind.Secondary, 14);
            _retry.name = "gamepad-retry-connection";
            _notice.Add(_retry);
            _connectView.Add(_notice);
            var connect = MainMenuView.AddMenuViewport(_connectView, "online-connect-scroll");
            _connectScroll = connect;
            _returnArea.style.flexShrink = 0;
            connect.Add(_returnArea);
            var nameRow = MenuSkin.Card(10);
            nameRow.name = "online-profile";
            nameRow.style.flexDirection = FlexDirection.Row;
            nameRow.style.flexWrap = Wrap.Wrap;
            nameRow.style.alignItems = Align.Center;
            nameRow.style.marginBottom = 10;
            _profilePortrait = new CitizenPortrait(48, true);
            _profilePortrait.name = "online-profile-portrait";
            _profilePortrait.style.marginRight = 12;
            nameRow.Add(_profilePortrait);
            _nameField = Ui.Text("", 19, Theme.Gold, true);
            _nameField.name = "online-profile-name";
            _nameField.enableRichText = false;
            _nameField.style.width = InterfaceLayout.OnlineNameFieldWidth;
            _nameField.style.maxWidth = Length.Percent(85);
            _nameField.style.whiteSpace = WhiteSpace.Normal;
            nameRow.Add(_nameField);
            RefreshNickname();
            var hint = Ui.Text(LocalizationService.Get("menu.online.profile_hint"), 14, MenuSkin.Muted);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.flexGrow = 1;
            hint.style.unityTextAlign = TextAnchor.MiddleRight;
            nameRow.Add(hint);
            connect.Add(nameRow);

            var methods = Ui.Row();
            methods.style.flexWrap = Wrap.Wrap;
            methods.style.marginBottom = 6;
            connect.Add(methods);
            var columns = Ui.Column();
            connect.Add(columns);

            // Keep both ways to start visible together, stacking them when the panel narrows.
            VisualElement StartOptions(VisualElement parent, Button host, string help, string joinTitle)
            {
                var options = Ui.Row();
                options.style.flexWrap = Wrap.Wrap;
                options.style.alignItems = Align.Stretch;
                VisualElement Section(string title, int basis)
                {
                    var section = MenuSkin.Card(14);
                    section.style.backgroundColor = MenuSkin.Inset;
                    section.style.flexBasis = basis;
                    section.style.flexGrow = 1;
                    section.style.flexShrink = 1;
                    section.style.marginBottom = 8;
                    section.Add(Ui.Text(LocalizationService.Get(title), 18, Theme.Gold, true));
                    options.Add(section);
                    return section;
                }
                var create = Section("menu.online.host", 320);
                create.style.marginRight = 8;
                create.Add(Note(help));
                host.style.marginTop = 10;
                create.Add(host);
                var joinSection = Section(joinTitle, 520);
                parent.Add(options);
                return joinSection;
            }

            Button TryLan(string id)
            {
                var action = MenuSkin.Button(LocalizationService.Get("menu.online.try_lan"),
                    () => { SelectMethod(2); _addressField.Focus(); }, ButtonKind.Secondary, 15);
                action.name = id;
                action.style.marginTop = 12;
                action.style.alignSelf = Align.FlexStart;
                return action;
            }

            var forms = new VisualElement[3];
            var tabs = new Button[3];
            // Unity Relay + Lobby — через интернет из любых сетей.
            var ugsCard = MenuSkin.Card(18f);
            ugsCard.name = "online-internet";
            ugsCard.style.marginBottom = 10;
            if (_ugs() == null)
            {
                ugsCard.Add(Note(LocalizationService.Get("menu.online.004")));
                ugsCard.Add(TryLan("gamepad-internet-to-lan"));
            }
            else
            {
                var hostUgs = MenuSkin.Button(LocalizationService.Get("menu.online.006"), HostUgs, ButtonKind.Primary, 17f);
                hostUgs.name = "gamepad-online-host-internet";
                var byInvitation = StartOptions(ugsCard, hostUgs, LocalizationService.Get("menu.online.005"), "menu.online.enter");
                var codeRow = Ui.Row();
                codeRow.style.flexWrap = Wrap.Wrap;
                codeRow.style.alignItems = Align.Center;
                codeRow.style.marginTop = 14f;
                _codeField = Field("", MenuInvitation.DraftLimit);
                _codeField.style.flexBasis = 170;
                _codeField.style.minWidth = 0;
                _codeField.style.flexGrow = 1f;
                _codeField.name = "online-code";
                _codeField.textEdition.placeholder = LocalizationService.Get("menu.online.code_hint");
                codeRow.Add(_codeField);
                codeRow.Add(MenuInvitation.Paste(_codeField, false, ShowConnect, MenuInvitation.RoomLimit));
                var byCode = MenuSkin.Button(LocalizationService.Get("menu.online.007"), () => JoinUgs(_codeField.value, true), ButtonKind.Secondary, 15f);
                byCode.style.marginLeft = 10f;
                byCode.name = "gamepad-online-code-join";
                var codeWarning = MenuInvitation.Bind(_codeField, byCode, MenuInvitation.RoomLimit, false,
                    () => JoinUgs(_codeField.value, true));
                _codeField.RegisterValueChangedCallback(_ => ClearFailure());
                codeRow.Add(byCode);
                byInvitation.Add(codeRow);
                byInvitation.Add(codeWarning);
                var listHeader = Ui.Row();
                listHeader.style.alignItems = Align.Center;
                listHeader.style.marginTop = 16f;
                var listTitle = Ui.Text(LocalizationService.Get("menu.online.008"), 15f, Theme.Text, true);
                listTitle.style.flexGrow = 1f;
                listHeader.Add(listTitle);
                var browse = MenuSkin.Button(LocalizationService.Get("menu.online.009"), RefreshOpenLobbies, ButtonKind.Ghost, 14f);
                browse.name = "gamepad-lobby-refresh";
                listHeader.Add(browse);
                ugsCard.Add(listHeader);
                _seatFilter = MenuSkin.Button("", () =>
                {
                    _freeOnly = !_freeOnly;
                    UpdateSeatFilter();
                    _applyLobbyFilters?.Invoke();
                }, ButtonKind.Secondary, 13);
                _seatFilter.name = "gamepad-lobby-free";
                UpdateSeatFilter();
                var filters = Ui.Row();
                filters.style.flexWrap = Wrap.Wrap;
                filters.style.alignItems = Align.Center;
                filters.style.marginTop = 6;
                _seatFilter.style.marginRight = 10;
                filters.Add(_seatFilter);
                _lobbySearch = new MenuSearchBar("lobby-search", LocalizationService.Get("menu.online.search"), "", value =>
                {
                    _lobbyQuery = value;
                    _applyLobbyFilters?.Invoke();
                });
                _lobbySearch.style.flexBasis = 390;
                _lobbySearch.style.flexGrow = 1;
                _lobbySearch.style.marginBottom = 0;
                filters.Add(_lobbySearch);
                ugsCard.Add(filters);
                Ui.Show(_lobbySearch, false);
                Ui.Show(_seatFilter, false);
                _openLobbies = Ui.Column();
                _openLobbies.style.marginTop = 6f;
                _openLobbies.name = "online-rooms";
                _openLobbies.Add(SocialDirectory.Notice("lobby-intro", SocialDirectory.Text("browse"),
                    LocalizationService.Get("menu.online.010"), SocialDirectory.Text("find"), RefreshOpenLobbies));
                ugsCard.Add(_openLobbies);
            }
            columns.Add(ugsCard);

            // Steam
            var steamCard = MenuSkin.Card(18f);
            steamCard.name = "online-steam";
            steamCard.style.marginBottom = 10;
            var steam = NetPlatforms.Steam;
            if (steam == null)
            {
                steamCard.Add(Note(LocalizationService.Get("menu.online.011")));
            }
            else if (!steam.Available)
            {
                steamCard.Add(SocialDirectory.Notice("steam-offline", LocalizationService.Get("menu.online.036"),
                    steam.Problem, error: true));
            }
            else
            {
                steamCard.Add(Note(LocalizationService.Get("menu.online.012")));
                var host = MenuSkin.Button(LocalizationService.Get("menu.online.013"), HostSteam, ButtonKind.Primary, 17f);
                host.style.marginTop = 10f;
                steamCard.Add(host);
                var friendsHeader = Ui.Row();
                friendsHeader.style.alignItems = Align.Center;
                friendsHeader.style.marginTop = 16f;
                var friendsTitle = Ui.Text(LocalizationService.Get("menu.online.014"), 15f, Theme.Text, true);
                friendsTitle.style.flexGrow = 1f;
                friendsHeader.Add(friendsTitle);
                friendsHeader.Add(MenuSkin.Button(LocalizationService.Get("menu.online.009"), RefreshFriends, ButtonKind.Ghost, 13f));
                steamCard.Add(friendsHeader);
                _friends = Ui.Column();
                _friends.style.marginTop = 6f;
                steamCard.Add(_friends);
            }
            if (steam == null || !steam.Available)
            {
                steamCard.Add(TryLan("gamepad-steam-to-lan"));
            }
            columns.Add(steamCard);

            // Локальная сеть
            var lanCard = MenuSkin.Card(18f);
            lanCard.name = "online-lan";
            var hostLan = MenuSkin.Button(LocalizationService.Get("menu.online.016"), HostLan, ButtonKind.Primary, 17f);
            hostLan.name = "gamepad-online-host-lan";
            var byAddress = StartOptions(lanCard, hostLan,
                string.Format(LocalizationService.Get("menu.online.dynamic.lan_help"), TcpTransport.DefaultPort),
                "menu.online.connect_lan");
            byAddress.Add(Note(LocalizationService.Get("menu.online.018")));
            var joinRow = Ui.Row();
            joinRow.style.flexWrap = Wrap.Wrap;
            joinRow.style.alignItems = Align.Center;
            joinRow.style.marginTop = 16f;
            _addressField = Field(PlayerPrefs.GetString(AddressKey, "127.0.0.1"), MenuInvitation.DraftLimit);
            _addressField.style.flexBasis = 190;
            _addressField.style.minWidth = 0;
            _addressField.style.flexGrow = 1f;
            _addressField.name = "online-address";
            _addressField.textEdition.placeholder = LocalizationService.Get("menu.online.address_hint");
            joinRow.Add(_addressField);
            joinRow.Add(MenuInvitation.Paste(_addressField, true, ShowConnect, MenuInvitation.LanLimit));
            var join = MenuSkin.Button(LocalizationService.Get("menu.online.017"), JoinLan, ButtonKind.Secondary, 15f);
            join.style.marginLeft = 10f;
            join.name = "gamepad-online-address-join";
            var addressWarning = MenuInvitation.Bind(_addressField, join, MenuInvitation.LanLimit, true, JoinLan);
            _addressField.RegisterValueChangedCallback(_ => ClearFailure());
            joinRow.Add(join);
            byAddress.Add(joinRow);
            byAddress.Add(addressWarning);
            columns.Add(lanCard);

            // Keep each connection form alive when switching methods (addresses, codes and filters).
            forms[0] = ugsCard;
            forms[1] = steamCard;
            forms[2] = lanCard;
            var labels = new[] { LocalizationService.Get("menu.online.003"), "Steam", LocalizationService.Get("menu.online.015") };
            void SelectMethod(int active)
            {
                for (int i = 0; i < forms.Length; i++)
                {
                    bool selected = i == active;
                    Ui.Show(forms[i], selected);
                    MenuSkin.SelectTab(tabs[i], selected);
                }
                connect.scrollOffset = Vector2.zero;
                if (_session == null && _lobbyView != null) ShowConnect("");
            }
            for (int i = 0; i < forms.Length; i++)
            {
                int index = i;
                var tab = MenuSkin.Button(labels[i], () => SelectMethod(index), ButtonKind.Secondary, 15);
                tab.name = "gamepad-connect-method-" + i;
                tab.style.flexGrow = 1;
                tab.style.flexBasis = 180;
                tab.style.marginRight = tab.style.marginBottom = 5;
                tab.style.whiteSpace = WhiteSpace.Normal;
                methods.Add(tab);
                tabs[i] = tab;
                tab.style.minHeight = 42;
            }
            SelectMethod(_ugs() != null ? 0 : steam != null && steam.Available ? 1 : 2);

            // ------------------------------------------------------------ Лобби
            _lobbyView = Ui.Column();
            Root.Add(_lobbyView);
            var lobbyHeader = Title(LocalizationService.Get("menu.online.019"), Leave);
            _lobbyTitle = lobbyHeader.Q<Label>();
            _lobbyView.Add(lobbyHeader);
            var lobby = MainMenuView.AddMenuViewport(_lobbyView, "online-lobby-scroll");
            _lobbyHint = Note("");
            _lobbyHint.enableRichText = false;
            _lobbyHint.style.marginBottom = 10f;
            lobby.Add(_lobbyHint);
            _inviteDetails = Ui.Column();
            _inviteDetails.name = "online-invite-details";
            lobby.Add(_inviteDetails);

            var seatsCard = MenuSkin.Card(18f);
            seatsCard.Add(Ui.Text(LocalizationService.Get("menu.online.020"), 18f, Theme.Text, true));
            _rosterSummary = Note("");
            _rosterSummary.name = "online-roster-summary";
            seatsCard.Add(_rosterSummary);
            var connectionWarning = Note("");
            connectionWarning.name = "online-link-warning";
            connectionWarning.style.color = Theme.Gold;
            connectionWarning.enableRichText = false;
            Ui.Show(connectionWarning, false);
            seatsCard.Add(connectionWarning);
            connectionWarning.schedule.Execute(() =>
            {
                string warning = LinkWarning(_session);
                if (warning == connectionWarning.text) return;
                connectionWarning.text = warning;
                Ui.Show(connectionWarning, warning.Length > 0);
            }).Every(250);
            _seatStrip = Ui.Row();
            _seatStrip.name = "online-seat-strip";
            _seatStrip.style.marginTop = 8;
            seatsCard.Add(_seatStrip);
            _seatsList = Ui.Column();
            _seatsList.style.marginTop = 10f;
            seatsCard.Add(_seatsList);
            lobby.Add(seatsCard);

            _hostControls = Ui.Column();
            _hostControls.style.marginTop = 14f;

            _inviteButton = MenuSkin.Button(LocalizationService.Get("menu.online.021"), () => _session?.Transport.Invite(), ButtonKind.Secondary, 15f);
            _addBotButton = MenuSkin.Button(LocalizationService.Get("menu.online.022"), () => (_session as HostSession)?.AddBot(0), ButtonKind.Secondary, 15f);
            _timerButton = MenuSkin.Button("", CycleTimer, ButtonKind.Secondary, 15f);
            _scenarioButton = MenuSkin.Button("", CycleScenario, ButtonKind.Secondary, 15f);
            _mapButton = MenuSkin.Button("", CycleMap, ButtonKind.Secondary, 15f);
            _modeButton = MenuSkin.Button("", () => { _setup.cooperative = !_setup.cooperative; _setup.Save(); RefreshLobby(); }, ButtonKind.Secondary, 15f);
            _coopDifficultyButton = MenuSkin.Button("", () =>
            {
                _setup.coopDifficulty = (int)CooperativeDifficulty.Next(_setup.coopDifficulty);
                _setup.Save();
                RefreshLobby();
            }, ButtonKind.Secondary, 15f);
            _startButton = MenuSkin.Button(LocalizationService.Get("menu.online.023"), StartGame, ButtonKind.Primary, 17f);
            VisualElement ToolsRow(string id, params Button[] buttons)
            {
                var row = Ui.Row();
                row.name = id;
                row.style.flexWrap = Wrap.Wrap;
                foreach (var button in buttons)
                {
                    button.style.marginRight = 6;
                    button.style.marginBottom = 6;
                    button.style.flexGrow = 1;
                    button.style.maxWidth = Length.Percent(98);
                    button.style.whiteSpace = WhiteSpace.Normal;
                    button.style.height = StyleKeyword.Auto;
                    button.style.minHeight = 38;
                    row.Add(button);
                }
                return row;
            }
            _hostControls.Add(ToolsRow("online-invitations", _inviteButton, _addBotButton));
            var settings = MenuSkin.Card(14);
            settings.style.marginTop = 6;
            settings.Add(Ui.SectionTitle(LocalizationService.Get("menu.online.settings")));
            settings.Add(ToolsRow("online-mode", _modeButton, _coopDifficultyButton, _timerButton));
            settings.Add(ToolsRow("online-world", _mapButton, _scenarioButton));
            _diagram = new MainMenuView.CityDiagram { name = "online-city-diagram" };
            settings.Add(_diagram);
            _matchDetails = Note("");
            settings.Add(_matchDetails);
            _hostControls.Add(settings);
            _startHint = Note("");
            _startHint.style.color = Theme.Gold;
            _hostControls.Add(_startHint);
            _lobbyError = Note("");
            _lobbyError.enableRichText = false;
            Ui.Show(_lobbyError, false);
            _hostControls.Add(_lobbyError);
            _startButton.style.marginTop = 10;
            _hostControls.Add(_startButton);
            lobby.Add(_hostControls);

            _waitLabel = Ui.Text(LocalizationService.Get("menu.online.024"), 16f, MenuSkin.Muted);
            _waitLabel.style.marginTop = 14f;
            lobby.Add(_waitLabel);

            ShowConnect("");
            RefreshFriends();
        }

        const string AddressKey = "CityHighways.Net.Address";

        string DefaultName() => Profiles.Active.name;
        internal void RefreshNickname()
        {
            _nameField.text = DefaultName();
            _profilePortrait.Set(PixelCitizen.Selected(Profiles.Active));
            RefreshReturn();
        }

        string PlayerName => DefaultName();

        // ================================================================== Подключение

        void HostLan() => ChooseRoom(null, () => Open(new HostSession(TcpTransport.Host(),
            CityHighwaysApp.LoadMap, PlayerName), LocalizationService.Get("menu.online.026"), HostLan));

        void RefreshReturn()
        {
            ClearJoinChoice();
            _returnArea.Clear();
            var offer = _app?.FindReturn();
            if (offer == null || !offer.CanReturn) return;
            _returnArea.Add(offer.Panel(() => ReturnToMatch(offer), () =>
            {
                if (_session != null || _app.Interrupted != offer) return;
                _app.ForgetMatch(offer);
                ShowConnect("");
                RefreshReturn();
                _connectScroll.scrollOffset = Vector2.zero;
                UiGamepadFocus.EnsureFocus(_connectView);
            }));
            var resume = _returnArea.Q<Button>("gamepad-return-match");
            resume.schedule.Execute(() =>
            {
                if (_session != null || _joinChoice != null || _app.Interrupted != offer ||
                    !_returnArea.Contains(resume) || !UiGamepadFocus.IsEligible(resume, _connectView)) return;
                _connectScroll.scrollOffset = Vector2.zero;
                resume.Focus();
            });
        }

        void ClearJoinChoice()
        {
            _joinChoice?.RemoveFromHierarchy();
            _joinChoice = null;
            Ui.Show(_returnArea, true);
        }

        void CancelJoinChoice()
        {
            ClearJoinChoice();
            _returnArea.Q<Button>("gamepad-return-match")?.Focus();
        }

        // All manual invitation routes pass through here before opening a socket
        // or joining a platform lobby. Only an explicit return reuses a seat.
        void JoinInvitation(string destination, Func<INetTransport> connect, string status,
            Action retry, string unavailable)
        {
            void JoinNew()
            {
                INetTransport transport;
                try { transport = connect(); }
                catch (Exception) { transport = null; }
                if (transport == null) { ShowConnect(unavailable); return; }
                OpenClient(transport, destination, status, retry);
            }

            ChooseRoom(destination, JoinNew);
        }

        // Creating a room also replaces an existing return card once the game
        // starts. Ask before opening any transport. An empty destination means host.
        void ChooseRoom(string destination, Action open)
        {
            if (_session != null) return;
            ShowConnect("");
            var offer = _app?.Interrupted;
            if (offer == null || !offer.CanReturn)
            {
                open();
                return;
            }
            var intent = offer.RoomIntent(destination);
            _joinChoice = offer.JoinChoice(
                () => _session == null && _app.Interrupted == offer && offer.Target.Current,
                () => { ClearJoinChoice(); ReturnToMatch(offer); },
                () => { ClearJoinChoice(); open(); },
                CancelJoinChoice, intent);
            Ui.Show(_returnArea, false);
            _connectScroll.Insert(0, _joinChoice);
            _connectScroll.scrollOffset = Vector2.zero;
            _joinChoice.Q<Button>("gamepad-return-match")?.Focus();
        }

        internal void ReturnToMatch(OnlineMatchReturn offer)
        {
            if (_session != null || offer == null || _app.Interrupted != offer) return;
            if (!offer.CanReturn)
            {
                RefreshReturn();
                ShowConnect(!offer.Fresh
                    ? CampaignText.T("This rejoin card expired. Ask the host for a new invitation.",
                        "Срок действия карточки истёк. Попросите новое приглашение у ведущего.")
                    : CampaignText.T("Check the active profile and mode access.",
                        "Проверьте активный профиль и доступ к режиму."));
                return;
            }
            string account = OnlineMatchReturn.Route.CurrentAccount();
            string savedSeat = offer.Restored
                ? _app.ReturnShelf.ResumeSeat(Profiles.Active, account, offer)
                : _app.ReconnectCredentials.ActiveSeat(Profiles.Active, offer.Target.Owner, account, offer.Target.Destination);
            if (savedSeat == null)
            {
                RefreshReturn();
                ShowConnect(CampaignText.T("Seat unavailable. Ask the host for a new invitation.",
                    "Данные места недоступны. Попросите новое приглашение у ведущего."));
                return;
            }
            INetTransport transport;
            try { transport = offer.Target.Connect(_ugs); }
            catch (Exception) { transport = null; }
            if (transport == null)
            {
                ShowConnect(CampaignText.T("Service unavailable. Check your connection and try again.",
                    "Сервис недоступен. Проверьте подключение и повторите попытку."));
                return;
            }
            OpenClient(transport, offer.Target.Destination, CampaignText.T("Checking your seat and match history…",
                "Проверяем место и историю партии…"), () => ReturnToMatch(offer), offer, savedSeat);
        }

        void OpenClient(INetTransport transport, string destination, string status, Action retry,
            OnlineMatchReturn returning = null, string savedSeat = null)
        {
            if (_session != null) { transport.Dispose(); return; }
            var profile = Profiles.Active;
            string account = OnlineMatchReturn.Route.CurrentAccount();
            string owner = returning == null ? CampaignStorage.Owner(profile, true) : returning.Target.Owner;
            var route = returning?.Target ?? new OnlineMatchReturn.Route(profile, owner, account, destination);
            if (!route.Current) { transport.Dispose(); RefreshReturn(); return; }
            var cache = _app.ReconnectCredentials;
            string key = returning == null ? ReconnectCredentialCache.NewKey() : savedSeat;
            if (!ReconnectCredentialCache.IsValid(key)) { transport.Dispose(); RefreshReturn(); return; }
            var client = new ClientSession(transport, CityHighwaysApp.LoadMap, PlayerName, reconnectKey: key,
                returnMatchId: returning?.MatchId, returnSeat: returning?.Seat ?? -1,
                canJoin: () => route.Current && (returning == null ||
                    (_app.Interrupted == returning && returning.CanReturn)));
            Open(client, status, retry, route, returning, () => cache.CommitStarted(profile, owner, account, destination, key));
        }

        void ClearFailure()
        {
            if (_session == null && _lobbyView != null && (_joinChoice != null || !string.IsNullOrEmpty(_status.text)))
                ShowConnect("");
        }

        internal static bool HasFreeSeat(int players, int capacity) =>
            players >= 0 && capacity > 0 && players < capacity;

        void JoinLan()
        {
            string address = (_addressField.value ?? "").Trim();
            if (address.Length == 0)
            {
                ShowConnect(LocalizationService.Get("menu.online.address_required"));
                _addressField.Focus();
                return;
            }
            if (!MenuInvitation.TryValue(address, MenuInvitation.LanLimit, true, out _))
            {
                ShowConnect(LocalizationService.Get("menu.invite.invalid_address"));
                _addressField.Focus();
                return;
            }
            JoinInvitation("lan:" + address.ToLowerInvariant(), () =>
            {
                PlayerPrefs.SetString(AddressKey, address);
                return TcpTransport.Connect(address);
            }, LocalizationService.Get("menu.online.027"), JoinLan,
                CampaignText.T("Could not open the LAN connection.", "Не удалось подключиться по локальной сети."));
        }

        void HostUgs() => ChooseRoom(null, CreateUgsRoom);

        void CreateUgsRoom()
        {
            var transport = _ugs()?.CreateHost($"{PlayerName} · {GameIdentity.BuildProduct}", NetSession.MaxSeats);
            if (transport == null)
            {
                ShowConnect(LocalizationService.Get("menu.online.028"));
                return;
            }
            Open(new HostSession(transport, CityHighwaysApp.LoadMap, PlayerName), LocalizationService.Get("menu.online.029"), HostUgs);
        }

        void JoinUgs(string codeOrId, bool byCode)
        {
            codeOrId = (codeOrId ?? "").Trim();
            if (codeOrId.Length == 0)
            {
                ShowConnect(LocalizationService.Get("menu.online.030"));
                return;
            }
            if (byCode && !MenuInvitation.TryValue(codeOrId, MenuInvitation.RoomLimit, false, out _))
            {
                ShowConnect(LocalizationService.Get("menu.invite.invalid_code"));
                _codeField?.Focus();
                return;
            }
            JoinInvitation((byCode ? "ugs-code:" : "ugs-id:") + codeOrId,
                () => byCode ? _ugs()?.JoinByCode(codeOrId) : _ugs()?.JoinById(codeOrId),
                LocalizationService.Get("menu.online.031"), () => JoinUgs(byCode ? _codeField.value : codeOrId, byCode),
                LocalizationService.Get("menu.online.028"));
        }

        void UpdateSeatFilter() =>
            _seatFilter.text = (_freeOnly ? "✓ " : "") + LocalizationService.Get("menu.online.free_only");

        internal static bool MatchesLobby(string name, bool joinable, bool freeOnly, string[] terms) =>
            (!freeOnly || joinable) && MenuSearchBar.Matches(name, terms);

        internal static int FreeSeats(string id, int players, int capacity) =>
            !string.IsNullOrWhiteSpace(id) && HasFreeSeat(players, capacity) ? capacity - players : 0;

        static VisualElement PagedRooms(VisualElement parent, string id, System.Collections.Generic.List<VisualElement> matches, out MenuPager pager)
        {
            var list = Ui.Row();
            list.name = id + "-results";
            list.style.flexWrap = Wrap.Wrap;
            list.style.alignItems = Align.Stretch;
            list.style.flexShrink = 0;
            parent.Add(list);
            var empty = Note(LocalizationService.Get("menu.stats.no_results"));
            parent.Add(empty);
            pager = new MenuPager(id, 6, (start, end) =>
            {
                list.Clear();
                for (int i = start; i < end; i++)
                {
                    var item = matches[i];
                    item.style.flexBasis = 490;
                    item.style.flexGrow = 1;
                    item.style.flexShrink = 1;
                    item.style.marginRight = 6;
                    list.Add(item);
                }
                Ui.Show(empty, matches.Count == 0);
            });
            parent.Add(pager);
            return list;
        }

        internal static bool ValidRoom(OpenLobby room) => !string.IsNullOrWhiteSpace(room.Id)
            && room.MaxPlayers > 0 && room.Players >= 0 && room.Players <= room.MaxPlayers;

        internal static OpenLobby[] Rooms(System.Collections.Generic.IEnumerable<OpenLobby> rooms, SocialDirectory.Order order)
        {
            return SocialDirectory.Sort(rooms, order, r => FreeSeats(r.Id, r.Players, r.MaxPlayers),
                r => ValidRoom(r) ? r.Players : -1, r => r.Name ?? "").ToArray();
        }

        void RefreshOpenLobbies()
        {
            if (_session != null || _openLobbies == null) return;
            var provider = _ugs();
            // The refresh action stays attached even when a retry or the empty list is replaced.
            var focus = Root.panel?.focusController?.focusedElement as VisualElement;
            if (focus != null && _openLobbies.Contains(focus)) Root.Q<Button>("gamepad-lobby-refresh")?.Focus();
            int request = ++_lobbyRequest;
            _applyLobbyFilters = null;
            if (!ReferenceEquals(provider, _lastProvider)) _lastRooms = null;
            _lastProvider = provider;
            Ui.Show(_lobbySearch, false);
            Ui.Show(_seatFilter, false);
            _openLobbies.Clear();
            if (provider == null)
            {
                _openLobbies.Add(SocialDirectory.Notice("lobby-offline", SocialDirectory.Text("offline"),
                    LocalizationService.Get("menu.online.004"), LocalizationService.Get("menu.online.retry"),
                    RefreshOpenLobbies, true));
                return;
            }
            _openLobbies.Add(Note(LocalizationService.Get("menu.online.032")));
            provider.QueryLobbies((lobbies, error) =>
            {
                if (request != _lobbyRequest) return;
                _openLobbies.Clear();
                if (!ReferenceEquals(provider, _ugs()))
                {
                    _lastRooms = null;
                    _openLobbies.Add(SocialDirectory.Notice("lobby-changed", SocialDirectory.Text("changed"),
                        "", LocalizationService.Get("menu.online.retry"), RefreshOpenLobbies));
                    return;
                }
                bool stale = error != null;
                if (stale)
                {
                    var details = string.IsNullOrWhiteSpace(error) ? SocialDirectory.Text("network") : error;
                    if (_lastRooms?.Length > 0) details += "\n" + SocialDirectory.Text("stale");
                    _openLobbies.Add(SocialDirectory.Notice("lobby-failed", SocialDirectory.Text("failed"),
                        details, LocalizationService.Get("menu.online.retry"), RefreshOpenLobbies, true));
                }
                else _lastRooms = lobbies?.ToArray() ?? Array.Empty<OpenLobby>();
                if (_lastRooms == null || _lastRooms.Length == 0)
                {
                    if (!stale) _openLobbies.Add(SocialDirectory.Notice("lobby-empty", SocialDirectory.Text("empty"),
                        LocalizationService.Get("menu.online.034"), LocalizationService.Get("menu.online.009"), RefreshOpenLobbies));
                    return;
                }
                RenderRooms(request, provider, stale);
            });
        }

        void RenderRooms(int request, IUgsPlatform provider, bool stale)
        {
            var list = Ui.Column();
            list.name = "online-room-directory";
            _openLobbies.Add(list);
            var order = MenuSkin.Button(SocialDirectory.SortTitle(_roomOrder), null, ButtonKind.Secondary, 14);
            order.name = "gamepad-lobby-order";
            order.style.whiteSpace = WhiteSpace.Normal;
            var toolbar = Ui.Row();
            toolbar.style.flexWrap = Wrap.Wrap;
            toolbar.style.alignItems = Align.Center;
            toolbar.style.marginBottom = 8;
            order.style.marginRight = 8;
            toolbar.Add(order);
            list.Add(toolbar);
            order.clicked += () =>
            {
                if (request != _lobbyRequest || !_openLobbies.Contains(list)) return;
                _roomOrder = SocialDirectory.Next(_roomOrder);
                list.RemoveFromHierarchy();
                RenderRooms(request, provider, stale);
                _openLobbies.Q<Button>("gamepad-lobby-order")?.Focus();
            };
            var entries = new System.Collections.Generic.List<(VisualElement row, string name, bool joinable, int seats)>();
            var controls = Ui.Row();
            controls.style.alignItems = Align.Center;
            var less = MenuSkin.Button("−", null, ButtonKind.Secondary, 16);
            var more = MenuSkin.Button("+", null, ButtonKind.Secondary, 16);
            less.name = "gamepad-lobby-less";
            more.name = "gamepad-lobby-more";
            var needed = Ui.Text("", 14, Theme.Text, true);
            needed.style.unityTextAlign = TextAnchor.MiddleCenter;
            needed.style.flexGrow = 1;
            controls.Add(less);
            controls.Add(needed);
            controls.Add(more);
            controls.style.flexBasis = 250;
            controls.style.marginRight = 8;
            toolbar.Add(controls);
            void Adjust(int direction)
            {
                if (request != _lobbyRequest || !_openLobbies.Contains(list)) return;
                _minimumSeats = Math.Max(1, Math.Min(NetSession.MaxSeats, _minimumSeats + direction));
                _applyLobbyFilters?.Invoke();
                if (!less.enabledSelf) more.Focus();
                else if (!more.enabledSelf) less.Focus();
            }
            less.clicked += () => Adjust(-1);
            more.clicked += () => Adjust(1);
            var summary = Note("");
            summary.name = "lobby-directory-summary";
            summary.style.flexGrow = 1;
            summary.style.flexBasis = 230;
            summary.style.marginTop = 0;
            toolbar.Add(summary);
            var reset = MenuSkin.Button(SocialDirectory.Text("clear"), () =>
            {
                if (request != _lobbyRequest || !_openLobbies.Contains(list)) return;
                _minimumSeats = 1;
                _freeOnly = false;
                UpdateSeatFilter();
                _lobbySearch.ResetQuery();
            }, ButtonKind.Ghost, 14);
            reset.name = "gamepad-lobby-reset";
            toolbar.Add(reset);
            var matches = new System.Collections.Generic.List<VisualElement>();
            var page = PagedRooms(list, "gamepad-lobby-page", matches, out var pager);
            int index = 0;
            foreach (var lobby in Rooms(_lastRooms, _roomOrder))
            {
                var row = Ui.Row();
                row.name = "lobby-room-" + index;
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 6f;
                row.style.backgroundColor = MenuSkin.Inset;
                Ui.Padding(row, 8, 10);
                Ui.Radius(row, 3f);
                var info = Ui.Column();
                info.style.flexGrow = 1;
                info.style.flexShrink = 1;
                info.style.flexBasis = 188;
                info.style.marginRight = 5;
                string title = string.IsNullOrWhiteSpace(lobby.Name) ? SocialDirectory.Text("unnamed") : lobby.Name;
                var name = Ui.Text(title, 15, Theme.Text, true);
                name.enableRichText = false;
                name.style.minWidth = 0;
                name.style.flexShrink = 1;
                name.style.flexGrow = 1f;
                name.style.whiteSpace = WhiteSpace.Normal;
                row.style.flexWrap = Wrap.Wrap;
                info.Add(name);
                row.Add(info);
                string id = lobby.Id;
                int seats = FreeSeats(id, lobby.Players, lobby.MaxPlayers);
                bool available = HasFreeSeat(lobby.Players, lobby.MaxPlayers);
                bool invalid = !ValidRoom(lobby);
                row.style.borderLeftWidth = 4;
                row.style.borderLeftColor = stale || invalid ? MenuSkin.Muted : seats > 0 ? GameColors.Success : Theme.Gold;
                if (!invalid)
                {
                    info.Add(Note(SocialDirectory.Format("occupancy", lobby.Players, lobby.MaxPlayers, seats)));
                    SocialDirectory.Occupancy(info, lobby.Players, lobby.MaxPlayers);
                }
                var enter = MenuSkin.Button(LocalizationService.Get(stale || invalid ? "menu.online.unavailable" :
                    seats > 0 ? "menu.online.035" : "menu.online.full"), () =>
                {
                    if (stale || _session != null || !ReferenceEquals(_ugs(), provider) || !_openLobbies.Contains(list)) return;
                    if (request == _lobbyRequest && seats > 0 && page.Contains(row)) JoinUgs(id, false);
                }, ButtonKind.Secondary, 14f);
                enter.style.flexShrink = 0;
                enter.name = "gamepad-room-enter-" + index++;
                Ui.SetEnabled(enter, available && !invalid && !stale);
                row.Add(enter);
                entries.Add((row, title, seats > 0, seats));
            }
            Ui.Show(_lobbySearch, true);
            Ui.Show(_seatFilter, true);
            _applyLobbyFilters = () =>
            {
                var terms = MenuSearchBar.Terms(_lobbyQuery);
                Ui.Show(controls, _freeOnly);
                needed.text = string.Format(LocalizationService.Get("menu.online.seats"), _minimumSeats);
                Ui.SetEnabled(less, _minimumSeats > 1);
                Ui.SetEnabled(more, _minimumSeats < NetSession.MaxSeats);
                matches.Clear();
                long free = 0;
                foreach (var item in entries)
                {
                    if (!MatchesLobby(item.name, item.joinable, _freeOnly, terms) ||
                        (_freeOnly && item.seats < _minimumSeats)) continue;
                    free += item.seats;
                    matches.Add(item.row);
                }
                Ui.Show(reset, _freeOnly || _lobbyQuery.Length > 0);
                summary.text = stale ? SocialDirectory.Text("snapshot") :
                    string.Format(LocalizationService.Get("menu.online.available"), free);
                Ui.Show(summary, matches.Count > 0);
                _lobbySearch.Count(matches.Count, entries.Count);
                pager.Show(matches.Count);
            };
            _applyLobbyFilters();
        }

        void HostSteam() => ChooseRoom(null, CreateSteamRoom);

        void CreateSteamRoom()
        {
            var transport = NetPlatforms.Steam?.CreateHost(NetSession.MaxSeats);
            if (transport == null)
            {
                ShowConnect(LocalizationService.Get("menu.online.036"));
                return;
            }
            Open(new HostSession(transport, CityHighwaysApp.LoadMap, PlayerName), LocalizationService.Get("menu.online.037"), HostSteam);
        }

        /// <summary>Подключиться к лобби друга (из списка, по приглашению или с +connect_lobby).</summary>
        public void JoinSteam(ulong lobby)
        {
            if (_session != null) return;
            JoinInvitation("steam:" + lobby, () => NetPlatforms.Steam?.Join(lobby),
                LocalizationService.Get("menu.online.038"), () => JoinSteam(lobby),
                LocalizationService.Get("menu.online.036"));
        }

        void Open(NetSession session, string status, Action retry, OnlineMatchReturn.Route route = null,
            OnlineMatchReturn returning = null, Func<bool> commitSeat = null)
        {
            if (_session != null) { session.Dispose(); return; }
            // Оформление из активного профиля: хосту — на своё место, клиенту — в приветствие.
            var look = Profiles.Active.Look;
            _localCitizen = PixelCitizen.Selected(Profiles.Active);
            if (session is HostSession && session.Seats.Count > 0)
            {
                session.Seats[0].emblem = look.Emblem;
                session.Seats[0].title = look.Title;
                session.Seats[0].frame = look.Frame;
                session.Seats[0].outfit = _localCitizen.NetworkLook;
                session.Seats[0].clubTag = SocialCloud.ClubTag;
                session.Seats[0].clubLogo = SocialCloud.ClubLogoId;
            }
            else if (session is ClientSession client)
            {
                client.Emblem = look.Emblem;
                client.Title = look.Title;
                client.ClubTag = SocialCloud.ClubTag;
                client.ClubLogo = SocialCloud.ClubLogoId;
                client.Frame = look.Frame;
                client.Outfit = _localCitizen.NetworkLook;
            }
            var profile = Profiles.Active;
            string platform = OnlineMatchReturn.Route.CurrentAccount();
            bool CurrentPlayer() => ReferenceEquals(profile, Profiles.Active) &&
                platform == OnlineMatchReturn.Route.CurrentAccount() && (route == null || route.Current);
            _app.OpenNet(session);
            _session = session;
            // A return request may never silently join a fresh lobby at a reused address.
            void RejectReturn(bool changedPlayer = false)
            {
                if (_session != session) return;
                _session = null;
                _app.Tweener.After(0.01f, () => { if (_app.Net == session) _app.CloseNet(); });
                RefreshReturn();
                ShowConnect(changedPlayer ? PlayerChanged() :
                    CampaignText.T("Could not verify the previous match or seat. Check with the host.",
                        "Не удалось подтвердить прежнюю партию или место. Уточните у ведущего, продолжается ли игра."));
                UiGamepadFocus.EnsureFocus(_connectView);
            }
            session.SeatsChanged += () =>
            {
                if (_session != session) return;
                if (!CurrentPlayer()) { RejectReturn(true); return; }
                if (returning != null && !session.InGame) { RejectReturn(); return; }
                RefreshLobby();
            };
            session.Closed += text =>
            {
                if (_session != session) return;
                _session = null;
                // Закрываем на следующем кадре: событие пришло изнутри опроса этого же канала.
                _app.Tweener.After(0.01f, () => { if (_app.Net == session) _app.CloseNet(); });
                if (!CurrentPlayer())
                {
                    RefreshNickname();
                    ShowConnect(PlayerChanged());
                    return;
                }
                ShowConnect(OnlineConnectionCard.Failure(session, text));
                if (returning != null)
                {
                    RefreshReturn();
                    _connectScroll.scrollOffset = Vector2.zero;
                    _returnArea.Q<Button>("gamepad-return-match")?.Focus();
                    return;
                }
                _retryConnection = () =>
                {
                    if (CurrentPlayer()) retry();
                    else
                    {
                        RefreshNickname();
                        ShowConnect(PlayerChanged());
                        UiGamepadFocus.EnsureFocus(_connectView);
                    }
                };
                Ui.Show(_retry, true);
                _retry.Focus();
            };
            session.Started += () =>
            {
                if (_session != session) return;
                if (!CurrentPlayer()) { RejectReturn(true); return; }
                if (_app.Net != session ||
                    (returning != null && (_app.Interrupted != returning || !returning.CanReturn ||
                        !returning.Continues(session as ClientSession))))
                {
                    RejectReturn();
                    return;
                }
                StopConnecting();
                _session = null; // дальше сессией владеет партия
                _app.StartOnlineGame(route, returning, commitSeat);
            };
            session.Transport.Ready += () =>
            {
                if (_session != session || session.IsClosed || !session.IsHost) return;
                if (!CurrentPlayer()) { RejectReturn(true); return; }
                RefreshLobby();
            };
            ShowConnect("");
            // The input form is retained so cancellation keeps the typed address or code.
            Ui.Show(_connectScroll, false);
            _connectScroll.SetEnabled(false);
            _connection = new OnlineConnectionCard(session, status, returning != null, () =>
            {
                if (_session == session && _app.Net == session) Leave();
            });
            _connectView.Add(_connection);
            _connection.Cancel.Focus();
            if (session.IsHost && session.Transport.IsReady) RefreshLobby();
        }

        static string PlayerChanged() => CampaignText.T(
            "The active player changed. Check the profile before connecting again.",
            "Активный игрок изменился. Проверьте профиль перед повторным подключением.");

        void StopConnecting()
        {
            _connection?.RemoveFromHierarchy();
            _connection = null;
        }

        void Leave()
        {
            if (_joinChoice != null) { CancelJoinChoice(); return; }
            if (_session != null)
            {
                _session = null;
                _app.CloseNet();
                ShowConnect("");
                UiGamepadFocus.EnsureFocus(_connectView);
                return;
            }
            ShowConnect("");
            _back();
        }

        void ShowConnect(string error)
        {
            ClearJoinChoice();
            StopConnecting();
            Ui.Show(_connectView, true);
            Ui.Show(_lobbyView, false);
            _retryConnection = null;
            _inviteDetails.Clear();
            _invitationValues = Array.Empty<string>();
            Ui.Show(_connectScroll, true);
            _connectScroll.SetEnabled(true);
            Ui.Show(_returnArea, true);
            Ui.Show(_notice, !string.IsNullOrEmpty(error));
            Ui.Show(_retry, false);
            _status.style.color = new Color(1f, .62f, .5f);
            _status.text = error ?? "";
        }

        void RefreshFriends()
        {
            if (_friends == null) return;
            _friends.Clear();
            var steam = NetPlatforms.Steam;
            var lobbies = steam != null && steam.Available ? steam.FriendsInLobbies() : new System.Collections.Generic.List<JoinableLobby>();
            if (lobbies.Count == 0)
            {
                _friends.Add(SocialDirectory.Notice("steam-empty", SocialDirectory.Text("steam_empty"),
                    LocalizationService.Get("menu.online.039"), LocalizationService.Get("menu.online.009"), RefreshFriends));
                return;
            }
            var matches = new System.Collections.Generic.List<VisualElement>();
            var entries = new System.Collections.Generic.List<(string name, VisualElement row)>();
            MenuPager pager = null;
            MenuSearchBar search = null;
            search = new MenuSearchBar("steam-lobby-search", LocalizationService.Get("menu.online.friend_search"), _steamQuery, Filter);
            _friends.Add(search);
            var page = PagedRooms(_friends, "gamepad-steam-page", matches, out pager);
            foreach (var lobby in lobbies.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase))
            {
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 6f;
                row.style.backgroundColor = MenuSkin.Inset;
                Ui.Padding(row, 8, 10);
                Ui.Radius(row, 3);
                var name = Ui.Text(lobby.Name, 15f, Theme.Text);
                name.tooltip = lobby.Name;
                name.enableRichText = false;
                name.style.minWidth = 80;
                name.style.flexShrink = 1;
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                name.style.whiteSpace = WhiteSpace.NoWrap;
                name.style.flexGrow = 1f;
                row.style.flexWrap = Wrap.Wrap;
                row.Add(name);
                ulong id = lobby.Lobby;
                var join = MenuSkin.Button(LocalizationService.Get(id == 0 ? "menu.online.unavailable" : "menu.online.035"), () =>
                {
                    if (id != 0 && _friends.Contains(page) && page.Contains(row)) JoinSteam(id);
                }, ButtonKind.Secondary, 14f);
                Ui.SetEnabled(join, id != 0);
                row.Add(join);
                entries.Add((lobby.Name, row));
            }
            Filter(_steamQuery);
            void Filter(string query)
            {
                if (!_friends.Contains(search)) return;
                _steamQuery = query;
                var terms = MenuSearchBar.Terms(query);
                matches.Clear();
                foreach (var entry in entries)
                    if (MenuSearchBar.Matches(entry.name, terms)) matches.Add(entry.row);
                search.Count(matches.Count, entries.Count);
                pager.Show(matches.Count);
            }
        }

        // ================================================================== Лобби

        internal static bool CanRemoveSeat(System.Collections.Generic.IReadOnlyList<NetSeat> seats,
            int index, NetSeat expected) => expected != null && index > 0 && index < seats.Count &&
                ReferenceEquals(seats[index], expected);

        VisualElement RemovalControls(HostSession host, int index, NetSeat seat)
        {
            var controls = Ui.Row();
            void Remove()
            {
                if (ReferenceEquals(host, _session) && CanRemoveSeat(host.Seats, index, seat))
                    host.RemoveSeat(index);
            }
            if (seat.isBot)
            {
                controls.Add(MenuSkin.Button(LocalizationService.Get("menu.online.044"), Remove, ButtonKind.Ghost, 13));
                return controls;
            }
            Button ask = null, confirm = null, cancel = null;
            void Toggle(bool pending)
            {
                Ui.Show(ask, !pending);
                Ui.Show(confirm, pending);
                Ui.Show(cancel, pending);
                (pending ? cancel : ask).Focus();
            }
            ask = MenuSkin.Button(LocalizationService.Get("menu.online.045"), () => Toggle(true), ButtonKind.Ghost, 13);
            confirm = MenuSkin.Button(LocalizationService.Get("menu.online.confirm_disconnect"), Remove, ButtonKind.Secondary, 13);
            cancel = MenuSkin.Button(LocalizationService.Get("menu.online.keep"), () => Toggle(false), ButtonKind.Ghost, 13);
            controls.Add(ask);
            controls.Add(cancel);
            controls.Add(confirm);
            Ui.Show(confirm, false);
            Ui.Show(cancel, false);
            return controls;
        }

        internal static string SeatStyle(string id, ShopKind expected) =>
            !string.IsNullOrEmpty(id) && Profiles.Item(id)?.Kind == expected ? id : null;

        VisualElement SeatPortrait(NetSeat seat, int index, bool local)
        {
            var tile = Ui.Column();
            tile.style.justifyContent = Justify.Center;
            tile.style.alignItems = Align.Center;
            tile.style.width = tile.style.height = 44;
            tile.style.flexShrink = 0;
            tile.style.backgroundColor = MenuSkin.Inset;
            tile.style.marginRight = 10;
            Ui.Radius(tile, 3);
            var frame = SeatStyle(seat.frame, ShopKind.Frame);
            Ui.Border(tile, 2, frame != null ? Profiles.FrameColor(frame) : Palette.PlayerColor(index));
            var emblem = SeatStyle(seat.emblem, ShopKind.Emblem);
            var citizen = seat.isBot ? PixelCitizen.BotPortrait(index) :
                local ? _localCitizen : PixelCitizen.FromNetwork(seat.outfit);
            if (citizen != null)
            {
                var portrait = new CitizenPortrait(36, true);
                portrait.Set(citizen);
                tile.Add(portrait);
            }
            else if (!seat.isBot && emblem != null)
            {
                var badge = new ProfileBadge(26);
                badge.Set(emblem, Palette.PlayerColor(index));
                tile.Add(badge);
            }
            else tile.Add(Ui.Number((index + 1).ToString("00"), 18, Theme.Text, true));
            return tile;
        }

        void ShowInvitation(NetSession session)
        {
            if (!session.IsHost)
            {
                _lobbyHint.text = string.Format(LocalizationService.Get("menu.online.dynamic.host"), session.Seats[0].name);
                return;
            }
            var values = new System.Collections.Generic.List<string>();
            string copyLabel = "";
            void Add(string value, string label)
            {
                if (string.IsNullOrWhiteSpace(value) || values.Contains(value)) return;
                values.Add(value);
                copyLabel = label;
            }
            _lobbyHint.text = session.Transport.ConnectHint;
            if (session.Transport is ILobbyCodeSource lobby && !string.IsNullOrWhiteSpace(lobby.LobbyCode))
            {
                _lobbyHint.text = LocalizationService.Get("menu.invite.relay_hint");
                Add(lobby.LobbyCode, "menu.invite.copy_code");
            }
            else if (session.Transport is TcpTransport tcp && tcp.HostAddresses.Count > 0)
            {
                _lobbyHint.text = LocalizationService.Get("menu.invite.lan_hint");
                foreach (string address in tcp.HostAddresses) Add(address, "menu.invite.copy_address");
            }
            else if (session.Transport.CanInvite) _lobbyHint.text = LocalizationService.Get("menu.invite.steam_hint");

            // Keep focus on roster changes, replace stale invitation buttons on transport changes.
            if (_invitationValues.SequenceEqual(values)) return;
            _inviteDetails.Clear();
            _invitationValues = values.ToArray();
            foreach (string value in values)
            {
                int index = _inviteDetails.childCount;
                var snapshot = _invitationValues;
                var row = MenuInvitation.Display("online-invite-" + index, value, "gamepad-invite-copy-" + index,
                    LocalizationService.Get(copyLabel), () =>
                    {
                        if (_session != session || snapshot != _invitationValues || !session.Transport.IsReady) return false;
                        if (session.Transport is ILobbyCodeSource current && current.LobbyCode != value) return false;
                        if (session.Transport is TcpTransport lan && !lan.HostAddresses.Contains(value)) return false;
                        GUIUtility.systemCopyBuffer = value;
                        return true;
                    });
                _inviteDetails.Add(row);
            }
        }

        // Show the earliest expiring seat without rebuilding the lobby or
        // changing keyboard focus. Never include a transport address or key.
        internal static string LinkWarning(NetSession session)
        {
            if (session == null || session.IsClosed || session.InGame) return "";
            if (session is ClientSession guest && guest.LinkWarningSeconds > 0)
            {
                int left = guest.LinkWarningSeconds;
                return CampaignText.T($"No signal from the host · Disconnect in {left} s",
                    $"Нет связи с ведущим · До отключения {left} с");
            }
            if (session is HostSession host)
            {
                int earliest = int.MaxValue, seat = -1;
                for (int i = 1; i < host.Seats.Count; i++)
                {
                    int left = host.SeatWarningSeconds(i);
                    if (left <= 0 || left >= earliest) continue;
                    earliest = left;
                    seat = i;
                }
                if (seat >= 0)
                {
                    string player = host.Seats[seat].name;
                    return CampaignText.T($"No signal from {player} · Seat opens in {earliest} s",
                        $"Нет связи с игроком {player} · Место освободится через {earliest} с");
                }
            }
            return "";
        }

        void RefreshLobby()
        {
            var session = _session;
            if (session == null) return;
            bool host = session.IsHost;
            if (!host && session.Seats.Count == 0) return; // ещё ждём ответа хоста
            bool entered = _connectView.style.display.value != DisplayStyle.None;
            StopConnecting();
            Ui.Show(_connectView, false);
            Ui.Show(_lobbyView, true);
            if (entered) _lobbyView.schedule.Execute(() =>
            {
                if (_session == session && _lobbyView.panel != null) UiGamepadFocus.EnsureFocus(_lobbyView);
            });

            _lobbyTitle.text = string.Format(LocalizationService.Get("menu.online.dynamic.lobby"), session.Transport.Kind);
            _lobbyTitle.tooltip = _lobbyTitle.text;
            ShowInvitation(session);

            Ui.Show(_lobbyError, false);
            int bots = session.Seats.Count(s => s.isBot);
            _rosterSummary.text = string.Format(LocalizationService.Get("menu.new_game.seats_summary"),
                session.Seats.Count - bots, bots) + "   ·   " +
                string.Format(LocalizationService.Get("menu.online.dynamic.free_seats"), NetSession.MaxSeats - session.Seats.Count);
            _seatStrip.Clear();
            for (int i = 0; i < NetSession.MaxSeats; i++)
            {
                var slot = Ui.Box();
                slot.style.flexGrow = 1;
                slot.style.flexBasis = 0;
                slot.style.marginRight = 4;
                slot.style.height = 6;
                slot.style.backgroundColor = i < session.Seats.Count ? Palette.PlayerColor(i) : MenuSkin.Edge;
                _seatStrip.Add(slot);
            }
            _seatsList.Clear();
            for (int i = 0; i < session.Seats.Count; i++)
            {
                var seat = session.Seats[i];
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 8f;
                bool local = i == session.LocalSeat;
                row.name = "online-seat-" + i;
                row.style.backgroundColor = local ? MenuSkin.Blue : MenuSkin.Inset;
                Ui.Radius(row, 3);
                Ui.Padding(row, 6, 9);
                Ui.Border(row, 1, local ? Theme.Gold : MenuSkin.Edge);
                row.style.borderLeftWidth = 4;
                row.style.borderLeftColor = Palette.PlayerColor(i);
                row.Add(SeatPortrait(seat, i, local));
                // Логотип клуба строителей — рядом с именем (награда за цели недели).
                if (!seat.isBot && !string.IsNullOrEmpty(seat.clubLogo))
                {
                    var logo = new ClubLogo(seat.clubLogo, 26f);
                    logo.style.marginRight = 8f;
                    logo.tooltip = string.IsNullOrEmpty(seat.clubTag) ? LocalizationService.Get("menu.online.dynamic.club") : string.Format(LocalizationService.Get("menu.online.dynamic.club_tag"), seat.clubTag);
                    logo.pickingMode = PickingMode.Position;
                    row.Add(logo);
                }
                var name = Ui.Text(seat.name + (!seat.isBot && !string.IsNullOrEmpty(seat.clubTag) ? $"  [{seat.clubTag}]" : ""), 17f, Theme.Text, true);
                name.enableRichText = false;
                name.style.minWidth = 80;
                name.style.flexShrink = 1;
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                name.style.whiteSpace = WhiteSpace.NoWrap;
                name.style.flexGrow = 1f;
                row.style.flexWrap = Wrap.Wrap;
                var identity = Ui.Column();
                identity.style.flexGrow = 1;
                identity.style.flexShrink = 1;
                identity.style.flexBasis = 176;
                identity.style.minWidth = 0;
                name.tooltip = name.text;
                identity.Add(name);
                var title = SeatStyle(seat.title, ShopKind.Title);
                if (!seat.isBot && title != null)
                {
                    var subtitle = Ui.Text(Profiles.TitleText(title), 13, Theme.Gold);
                    subtitle.enableRichText = false;
                    subtitle.style.whiteSpace = WhiteSpace.Normal;
                    identity.Add(subtitle);
                }
                row.Add(identity);
                string tag = i == 0 ? LocalizationService.Get("menu.online.040") : seat.isBot ? LocalizationService.Get("menu.online.041") : LocalizationService.Get("menu.online.042");
                if (i == session.LocalSeat) tag += LocalizationService.Get("menu.online.043");
                var tagLabel = Ui.Text(tag, 14f, local ? Theme.Gold : MenuSkin.Muted, local);
                tagLabel.style.whiteSpace = WhiteSpace.Normal;
                tagLabel.style.marginRight = 12f;
                row.Add(tagLabel);
                if (host && i > 0) row.Add(RemovalControls((HostSession)session, i, seat));
                _seatsList.Add(row);
            }

            Ui.Show(_hostControls, host);
            Ui.Show(_waitLabel, !host);
            if (host)
            {
                var hostSession = (HostSession)session;
                Ui.Show(_inviteButton, session.Transport.CanInvite);
                Ui.SetEnabled(_addBotButton, hostSession.CanAddSeat);
                _timerButton.text = _turnSeconds > 0 ? string.Format(LocalizationService.Get("menu.online.dynamic.turn_timer"), _turnSeconds) : LocalizationService.Get("menu.online.046");
                _scenarioButton.text = LocalizationService.Get("menu.online.047") + ScenarioMenuLocalization.Title((ScenarioKind)Mathf.Clamp(_setup.scenario, 0, Scenarios.All.Count - 1));
                _mapButton.text = LocalizationService.Get("menu.online.048") + GameSetup.MapOf(_setup.mapResourcePath).DisplayTitle;
                _modeButton.text = _setup.cooperative ? LocalizationService.Get("menu.online.049") : LocalizationService.Get("menu.online.050");
                Ui.Show(_coopDifficultyButton, _setup.cooperative);
                _coopDifficultyButton.text = CoopDifficultyText.Title(_setup.coopDifficulty);
                _coopDifficultyButton.tooltip = CoopDifficultyText.Hint(_setup.coopDifficulty);
                var scenario = (ScenarioKind)Mathf.Clamp(_setup.scenario, 0, Scenarios.All.Count - 1);
                _diagram.ShowCity(GameSetup.MapOf(_setup.mapResourcePath).Path, _maps);
                _matchDetails.text = GameSetup.MapOf(_setup.mapResourcePath).DisplayHint + "\n" +
                    ScenarioMenuLocalization.Summary(scenario);
                if (_setup.cooperative && session.Seats.Count >= 2)
                    _matchDetails.text += "\n" + MainMenuView.CoopDetails(_setup.coopDifficulty, session.Seats.Count);
                var mode = _setup.cooperative ? GameMode.Coop : GameMode.Classic;
                bool available = ModeAccess.Open(Profiles.Active, mode);
                _startHint.text = available ? LocalizationService.Get("menu.online.need_player") :
                    ModeTabs.Title(mode) + " · " + LocalizationService.Get("menu.access.guide");
                Ui.Show(_startHint, !available || session.Seats.Count < 2);
                Ui.SetEnabled(_inviteButton, hostSession.CanAddSeat);
                Ui.SetEnabled(_startButton, available && session.Seats.Count >= 2);
            }
        }

        readonly UnityEngine.UIElements.Button _scenarioButton;
        readonly UnityEngine.UIElements.Button _mapButton;
        readonly UnityEngine.UIElements.Button _modeButton;
        readonly UnityEngine.UIElements.Button _coopDifficultyButton;

        void CycleMap()
        {
            int index = Array.FindIndex(GameSetup.Maps, m => m.Path == GameSetup.MapOf(_setup.mapResourcePath).Path);
            _setup.mapResourcePath = GameSetup.Maps[(index + 1) % GameSetup.Maps.Length].Path;
            _setup.Save();
            RefreshLobby();
        }

        void CycleScenario()
        {
            _setup.scenario = (Mathf.Clamp(_setup.scenario, 0, Scenarios.All.Count - 1) + 1) % Scenarios.All.Count;
            _setup.Save();
            RefreshLobby();
        }

        void CycleTimer()
        {
            var options = GameSetup.TurnTimerOptions;
            int index = Array.IndexOf(options, _turnSeconds);
            _turnSeconds = options[(index + 1) % options.Length];
            RefreshLobby();
        }

        void StartGame()
        {
            if (!(_session is HostSession host) || host.Seats.Count < 2) return;
            if (!ModeAccess.Open(Profiles.Active, _setup.cooperative ? GameMode.Coop : GameMode.Classic)) return;
            // Те же правила раздачи персонажей и участков, что и в обычной партии.
            var setup = new GameSetup { roadPieces = _setup.roadPieces, scenario = _setup.scenario, cooperative = _setup.cooperative, coopDifficulty = _setup.coopDifficulty };
            // В сети персонажа в лобби не выбирают: каждый выберет из двух в начале партии.
            foreach (var seat in host.Seats)
                setup.players.Add(new PlayerSlot(seat.name, seat.isBot, seat.botLevel == 1 ? BotLevel.Random : BotLevel.Smart)
                    { character = seat.character == PlayerSlot.RandomCharacter ? PlayerSlot.DraftCharacter : seat.character });
            int seed = UnityEngine.Random.Range(0, int.MaxValue);
            var characters = setup.ResolveCharacters(new System.Random(seed ^ 0x5bd1e995));
            var start = new GameStartInfo
            {
                players = setup.PlayerNames().ToArray(),
                characters = characters.Select(c => (int)c).ToArray(),
                seed = seed,
                config = setup.CreateConfig()
            };
            try
            {
                host.StartGame(start, GameSetup.NewGameMap(_setup.mapResourcePath), _turnSeconds);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _lobbyError.text = LocalizationService.Get("menu.online.051") + e.Message;
                Ui.Show(_lobbyError, true);
            }
        }

        // ================================================================== Мелочи

        static VisualElement Title(string text, Action back)
        {
            var backButton = MenuSkin.Button(LocalizationService.Get("menu.online.052"), back, ButtonKind.Ghost, 15f);
            return MenuSectionHeader.Build(backButton, Ui.Text(text, 29f, Theme.Gold, true), MenuIcon.Glyph.Globe);
        }

        static Label Note(string text)
        {
            var label = Ui.Text(text, 13f, MenuSkin.Muted);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 6f;
            return label;
        }

        static TextField Field(string value, int maxLength)
        {
            var field = new TextField { value = value, maxLength = maxLength };
            field.style.fontSize = 16f;
            field.style.color = Theme.Text;
            Ui.Margin(field, 0f);
            var input = field.Q(className: TextField.inputUssClassName) ?? field;
            input.style.backgroundColor = MenuSkin.Inset;
            input.style.color = Theme.Text;
            input.style.minHeight = InterfaceLayout.OnlineInputMinHeight;
            Ui.Radius(input, 3f);
            Ui.Border(input, 1f, Theme.Line);
            Ui.Padding(input, 6f, 10f);
            GamepadTextEntry.InstallFocusBorder(field, input, Theme.Line);
            return field;
        }
    }
}
