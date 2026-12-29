// This file is compiled only into the two temporary Unity projects created by
// Test-NetRestart.ps1. Never load a real player profile or save a seat key.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;

public static class NetRestartProbe
{
    static string MapPath => "CityHighways/Maps/" + File.ReadAllText(FileAt("board.txt")).Trim();
    static bool Cooperative => File.Exists(FileAt("coop"));
    static string FileAt(string name) => Path.Combine(Environment.GetEnvironmentVariable("CITY_QA_DIR"), name);
    static CityMap Load(string path)
    {
        Require(path == MapPath, "Unexpected map");
        return JsonUtility.FromJson<CityMapDto>(File.ReadAllText(FileAt("board.json"))).ToMap();
    }

    static void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException("Network restart probe failed at " + step);
    }

    static void Until(NetSession session, Func<bool> test, string step)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!test())
        {
            Require(!File.Exists(FileAt("stop")) && !session.IsClosed &&
                clock.Elapsed.TotalSeconds < 180, step);
            session.Poll();
            Thread.Sleep(5);
        }
    }

    static ActionResult Keep(Game g, int seat) => g.KeepInitialContracts(seat,
        g.Players[seat].PendingContracts.Take(2).Select(c => c.Id).ToList());

    static void Publish(string name, string text)
    {
        File.WriteAllText(FileAt(name + ".new"), text);
        File.Move(FileAt(name + ".new"), FileAt(name));
    }

    static string State(NetSession session) => JsonUtility.ToJson(session.Game.CreateSave());

    public static void Host()
    {
        var wire = TcpTransport.HostLoopback();
        using var host = new HostSession(wire, Load, "Host");
        Publish("address", wire.HostAddresses.Single());
        Until(host, () => host.Seats.Count == 2, "lobby");
        host.StartGame(new GameStartInfo
        {
            players = new[] { "Host", "Guest" }, characters = new int[2],
            config = new GameConfig { Cooperative = Cooperative }, seed = 42
        }, MapPath, 0);
        Require(host.Perform(g => Keep(g, 0)).Success, "host contracts");
        Until(host, () => host.Game.History.Count == 2, "guest submission");
        Publish("accepted", "ok");
        Until(host, () => host.Seats[1].isBot, "temporary bot");
        var bot = new SmartBot(42);
        // Finish the host's opening turn. Exercise the temporary seat itself,
        // not just a history advance by the other player.
        for (int step = 0; host.Game.ActingPlayerIndex != 1 && step < 16; step++)
            Require(host.Perform(g => bot.Act(g)).Success, "host turn during absence");
        Require(host.Game.ActingPlayerIndex == 1, "temporary seat turn");
        Require(host.Perform(g => bot.Act(g)).Success, "intervening bot action");
        Require(host.Game.History.Skip(2).Any(c => c.player == 1), "bot played the missing guest's seat");
        host.Flush();
        int offset = host.Game.History.Count;
        Require(offset > 2, "history advanced");
        Publish("before.json", State(host));
        Until(host, () => !host.Seats[1].isBot && File.Exists(FileAt("resumed")), "seat reclaimed");
        if (host.Game.History.Count == offset && host.Game.ActingPlayerIndex == 0)
            Require(host.Perform(g => bot.Act(g)).Success, "host action after return");
        host.Flush();
        Until(host, () => host.Game.History.Count > offset, "next move");
        Publish("after.json", State(host));
        Until(host, () => File.Exists(FileAt("verified")), "final comparison");
        Require(File.ReadAllText(FileAt("after.json")) == State(host), "no repeated move");
        Publish("done", "passed");
    }

    static ClientSession Connect(string match = null)
    {
        string address = File.ReadAllText(FileAt("address"));
        Require(address.StartsWith("127.0.0.1:", StringComparison.Ordinal), "local address");
        return new ClientSession(TcpTransport.Connect(address), Load, "Guest",
            reconnectKey: Environment.GetEnvironmentVariable("CITY_QA_SEAT"),
            returnMatchId: match, returnSeat: match == null ? -1 : 1);
    }

    public static void Guest()
    {
        using var client = Connect();
        Until(client, () => client.InGame && client.Game.History.Count == 1, "guest start");
        Require(client.MapPath == MapPath && client.Game.IsCooperative == Cooperative, "guest board and rules");
        Require(client.Perform(g => Keep(g, 1)).Success, "submit contracts");
        // Stop polling before the reply. The fresh editor must be able to
        // distinguish our accepted submission from a similar action by a bot.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!File.Exists(FileAt("accepted")))
        {
            Require(clock.Elapsed.TotalSeconds < 15, "host accepted");
            Thread.Sleep(5);
        }
        Require(client.AwaitingHost && client.Game.History.Count == 1, "reply not consumed");
        Publish("pending", client.MatchId + "\n" + client.PendingMoveId);
        client.Transport.Dispose();
    }

    public static void Return()
    {
        var pending = File.ReadAllLines(FileAt("pending"));
        using var client = Connect(pending[0]);
        Until(client, () => client.InGame, "return");
        Require(client.MapPath == MapPath && client.Game.IsCooperative == Cooperative, "restored board and rules");
        Require(client.LocalSeat == 1 && client.MatchId == pending[0], "same match and seat");
        Require(client.CheckReturnedMove(pending[0], 1, 1, pending[1], 1) ==
            ClientSession.MoveConfirmation.Confirmed, "private receipt");
        Require(State(client) == File.ReadAllText(FileAt("before.json")), "history on return");
        int offset = client.Game.History.Count;
        bool guestActs = client.Game.ActingPlayerIndex == 1;
        Publish("resumed", "ok");
        if (guestActs)
        {
            var bot = new SmartBot(43);
            Require(client.Perform(g => bot.Act(g)).Success, "guest action after return");
        }
        Until(client, () => !client.AwaitingHost && client.Game.History.Count > offset &&
            File.Exists(FileAt("after.json")), "confirmed next move");
        if (guestActs)
            Require(client.LastMoveCheck?.Receipt == ClientSession.MoveConfirmation.Confirmed, "live receipt");
        Require(State(client) == File.ReadAllText(FileAt("after.json")), "final history");
        Publish("verified", "ok");
    }
}
