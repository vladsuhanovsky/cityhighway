# Rejoining a multiplayer seat

## Current behaviour · Stage 12, protocol 11

The home screen shows **Rejoin** on the Online play tile when the current player can use a return card. This takes priority over room counts, including delayed replies. Opening the page brings the card into view without starting a connection.

A manual LAN, Steam or UGS invitation uses a new seat key. With an available card, the menu offers **Rejoin match**, **Join new lobby** and **Cancel** before joining. The explanation distinguishes the original destination from a different one. Hosting a room offers **Create room** in place of **Join new lobby** and uses the same confirmation before opening the transport. The default LAN port may be omitted and lobby codes ignore case. UGS lobby IDs remain case-sensitive. Joining via a lobby ID and joining via a code are separate routes. Rejoining always uses the exact original destination.

Only a confirmed start in an unlocked mode replaces the previous seat. Cancelling, waiting in a lobby and failing to connect leave the previous return card available. If no valid card exists, a manual invitation cannot silently take over a bot. A regular lobby join and the dedicated rejoin action both recheck the active account and profile before sending player data.

The host owns the game. It keeps a disconnected player's seat while a bot plays. Updated peers exchange a signal every five seconds, show a warning after 15 seconds of silence and drop the link after 30 seconds. Local suspension can allow one additional exchange. A signal can trigger a history check but cannot acknowledge a submitted move.

For a new return card the client requests the running match ID before sending its name, appearance or seat key. The host checks the original seat and its credential. The client also checks the map, opening rules and confirmed history. Legacy cards without a match ID use the previous history checks. No outstanding move is automatically resubmitted. Match IDs distinguish games and do not authenticate the host. LAN TCP is plaintext.

A key is scoped to the local profile, platform account and exact destination. Windows can retain a separate return card and credential in the same OS sign-in session. A stored card expires after eight hours from its last save. The card displays the local deadline and time left, highlighting the final 15 minutes. A loaded card disables Rejoin at expiry. If the original client is still open, it keeps its in-memory seat and switches to a reminder to rejoin before closing the game. If the key cannot be read back correctly, the active session can still keep it in memory. **Leave without a return card** retires the card.

### Taking a break as a guest

During an active match, a guest with the original profile, platform account, mode access and in-memory seat key can choose **Leave and rejoin**. **Stay in match** cancels the dialog. The host must keep the match running. A bot can play while the guest is away.

Leaving with a card captures the last confirmed history and any pending receipt before closing the connection. The Online play page opens with **Rejoin match** selected. The guest decides when to reconnect. If the latest write and original key both read back correctly, the card shows the local deadline for restarting the game during the same Windows sign-in. Otherwise the guest must return before closing the game. **Forget match** asks for confirmation before removing the card. Cancelling an invitation leaves the card intact.

After writing a card the client checks the stored content and seat availability. A failed check is retried after 30 seconds even if no move was made. Disconnect forces an immediate attempt. If verification fails, the in-memory offer warns the player to rejoin before closing the game. Do not copy credentials, private invitations or profile data into test reports.

## Lost reply after a move

A host advertises receipt support in the private Start packet. An updated guest tags each submission with a fresh ID and the match ID. The host checks the seat, history offset and commands before recording the last fully accepted range for that seat. A bot taking over the seat does not overwrite that record. Only the returning owner receives the receipt. An ID grants no seat access.

A return card with a pending move stores the request ID and action count alongside the existing confirmed prefix. It contains no pending commands. On return, after checking the original match, seat and prefix, the guest compares the ID and the entire action range against the host history. The notification and journal distinguish three outcomes.

- **Accepted** means the host confirmed this submission.
- **Unconfirmed** means no matching receipt was found. Check the board even if the bot appears to have made the same move.
- **Unknown** covers older hosts and cards without a usable ID.

The client never resends the move on return. This is a protocol 11 extension. Older guests can still submit untagged moves. Receipts live only in the running host session.

## Delayed replies while still connected

Updated protocol 11 hosts advertise `liveReceipts` at Start. A new guest opts into private move receipts on Submit. On a successful submission the host encodes the public commands first, then includes the accepted ID and range only in the submitting seat's copy. For a rejected submission the host returns the current history and that seat's last accepted range. Other guests see only the ordinary actions.

A history check has a separate purpose from a receipt. The guest uses the pending move ID as `syncId` when checking a move, or a fresh ID for a standalone history repair. The two bounded attempts share this ID. A reply must identify the active match and outstanding check. Late replies to a previous wait cannot cancel the current countdown. Echoing the request ID alone never proves acceptance.

The guest checks the accepted range, ID and commands against its pending submission. If identical actions appear without the receipt, the journal warns the player and the guest still adopts the verified board. No automatic resend occurs. Without live receipt support, a matching action is described as found in history. A normal fast confirmation stays silent. The private Start receipt for a return after disconnect remains independent.

## In-game roster recovery

A new host starts the roster at revision 1. Each takeover or return changes the revision, even if the command history stays empty. Guests report the revision they have applied in the regular heartbeat. If a guest is behind, the host sends that guest the current roster. The repair contains no commands, private move receipt or seat credential. It uses no extra timer and cannot confirm a move. A late history snapshot can advance the game without rolling back a more recent roster. Revision 0 at Start keeps the original unversioned behavior for older hosts.

During a silent interruption the host sees the remaining seconds on the guest portrait and a warning in the player list. An explicit disconnect immediately hands the seat to the bot. Everyone sees an AI marker for a temporary replacement. Permanent bots have no such marker. A returning player gets a four-second OK indicator. The journal records transitions without a line for every second or repeated packet.

## Road changes after recovery

When a return or history repair supplies new actions, the guest journal records the number of road pieces, resources, contracts and road points at recovery. Arrows mark changes since the last confirmed board. Only the four totals are held in memory. After restarting, only the current values are shown. No hand contents or contract IDs are saved.

The road review groups missed changes by **All**, **My seat**, **Builds** and **Upgrades**. Filters with no results or the same results as All are hidden. Each group shows its own newest 12 changes and reports the total when truncated. An earlier local build can still be found under My seat after 12 newer changes by other seats. Each group keeps its own selection until the next recovery. Use the arrows to select a change. **Show** closes the journal, centres the camera and outlines that road for four seconds. This does not select a payment or send a command. The seat number identifies the seat that acted, including possible bot actions. The review does not identify a person or reveal a hand. Switching languages keeps the selection and the counts recorded at recovery time.

## Local Windows restart probe

From a Windows PowerShell console in a checkout, run the following command with the installed editor path.

```powershell
.\Tools\Test-NetRestart.ps1 -Unity 'C:\Program Files\Unity\Hub\Editor\6000.6.8f1\Editor\Unity.exe'
```

The default is a competitive match on Moscow. Use `-Map moscow`, `-Map amsterdam` or `-Map chongqing` to choose a board. Add `-Cooperative` for a cooperative match. The probe verifies the board and mode on both connections.

The optional `-OutputDirectory` argument must be a new directory. By default the script creates a unique folder under the system temporary directory. It leaves the two generated projects, logs and synthetic saves there for inspection. Use the same Unity version as the project. The editor must support concurrent headless instances for this local check.

The host binds only to 127.0.0.1 on an ephemeral port. One guest submits contracts, stops polling before the reply, then exits. The host gives the seat to a bot and advances the game. A second guest process rejoins with the same synthetic seat identity. The probe checks the match, seat, accepted range, state after the interruption and full save equality after the next action. Both guest processes receive the temporary key through their environment. The probe never opens the player's profile or Windows credential store.

This verifies a real process boundary and TCP framing on one machine. It does not exercise OS persistence of the return card, LAN discovery, the Steam or UGS transports, or a second device.

## Two-device acceptance checklist

Open the match journal on each device. The line above search shows the local history count and any temporary bots. Compare counts after the turn settles, then compare the actual actions. Equal counts alone do not prove equal histories. The guest sees its latest submission status even when a fast response produced no banner. The host can see the earliest guest timeout. The line is independent of the search and does not add events.

Run each applicable case on LAN, Steam and UGS with the same game build. Record the transport, build, operating systems, observed outcome and any service error with private details removed. Local loopback tests do not establish service availability.

| Case | Expected result |
| --- | --- |
| Interrupt a guest during another player's turn and let the bot act | The host keeps the game running. Rejoin returns to the same seat and the journal covers the intervening actions. |
| Rejoin after several builds and upgrades | Check the newest road first, switch languages and use Show on another road. Pan or rotate the board. The marker clears after four seconds and no action is added. |
| Let the bot build at the guest seat, followed by 12 or more changes from other seats | Open My seat, show the earlier build on the map, then switch groups and languages. Check the original selection and the frozen totals after a later move. |
| Open the exit dialog, then select Stay in match or press Back | Play continues. The host sees no disconnect. |
| Choose Leave and rejoin while a move is pending | A bot takes the seat. The return card shows the pending state. Rejoin checks the receipt once without resending the move. |
| Take a break with storage unavailable | The menu warns that the card is only in memory. Rejoin works while the game stays open. |
| Select Forget match, keep the card, then confirm removal on a second attempt | The first attempt keeps the card usable. After confirmation the card is gone, including after a restart. |
| Return to Home with a valid card and wait for lobby results | Rejoin remains visible. Selecting Online play shows the card and does not open a connection. |
| Try a different invitation, then try hosting on each transport | Verify the warning and cancel each time. No room is opened. Rejoin still uses the original destination. |
| Let the deadline pass while the online page stays open | A restored card disables Rejoin. An in-memory seat remains usable. |
| Follow the invitation again while the return card exists | The choice appears before opening a second connection. Cancelling preserves both the invitation form and card. |
| Enter the same room as a fresh guest while a game is running | The host refuses an unsolicited takeover. The original guest can still use the return card. |
| Reuse the LAN address for another game with identical settings | Rejoin refuses the different match. A fresh lobby join uses a new key. Leaving that lobby before start preserves the old card. |
| Restart on Windows without signing out, then switch accounts | The original profile can recover a valid saved seat. A different profile or account cannot reuse the card. |
| Let the host accept a guest move, then interrupt the connection before the reply | Rejoin reports acceptance once, including after a guest restart with a saved pending card. The board contains only one copy. |
| Interrupt delivery before the host accepts the request and let the bot perform the same action | The returning guest sees an unconfirmed move. No command is resent. Other guests see no private receipt. |
| Return with an older pending card | The journal says the status is unknown. The existing seat and history checks still apply. |
| Let a guest stop sending pulses for 15–29 seconds, then restore the link | The host sees a countdown and then OK. The guest keeps control. No duplicate journal entries or shifted portraits. |
| Keep a third player connected while a guest drops out and returns before the first move | The observer sees the temporary AI and then the original player, including the latest outfit. A permanent bot remains unmarked. |
| Delay delivery of an accepted move past both history requests, then deliver both replies | One confirmation appears. No duplicate command or notification. The observer sees the actions without a private receipt. |
| Deliver a previous history reply while a new move is pending | The new countdown and pending move survive. Only the current response completes the wait. |
| Resolve the same action on the host before the guest submission arrives | The guest sees that the action exists, with a warning that their submission was not confirmed. |
| Try a full or unavailable platform lobby | The player can retry after access returns. No old key is committed to a new game on failure. |

## Historical baseline · Stage 3

Protocol version 9 replaces nickname/peer-ID recovery with a random 256-bit client credential. Host stores it privately against the seat object; only the joining client's hello carries it. No credential is added to NetSeat, lobby broadcasts, game snapshots, saves or PlayerPrefs. An active seat cannot be claimed again, and original bots/public seats have no credential. Lobby removal/disconnect removes the reservation; in-game disconnect keeps the seat and credential while a bot plays.
