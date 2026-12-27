# LAN play

This Windows build targets trusted, low-latency IPv4 LANs. One of the players hosts the session. It must work offline without a third-party account. The existing GameObject prefabs, animated hitboxes, scene directors and character controller stay in use. Netcode for GameObjects (NGO) runs the listen server. A separate machine, public matchmaking, relay and host migration are outside this mode.

## Local dependencies

- `ProjectSettings/ProjectVersion.txt` — `m_EditorVersion: 6000.6.6f1`
- `Packages/manifest.json` — `"com.unity.netcode.gameobjects": "2.13.3"`
- `Packages/packages-lock.json` — `"com.unity.netcode.gameobjects": { "version": "2.13.3"` and `"com.unity.transport": { "version": "6.6.0"` (built in).
- NGO package source, `Runtime/Core/NetworkManager.cs` — `public bool StartHost()`, `public bool StartClient()`. `Runtime/Transports/UTP/UnityTransport.cs` — `public void SetConnectionData(string ipv4Address, ushort port, string listenAddress = null)`. `Runtime/Messaging/CustomMessageManager.cs` — `public event UnnamedMessageDelegate OnUnnamedMessage;`.
- Local package documentation checked in `terms-concepts/network-topologies.md`, `basics/connection-approval.md`, `advanced-topics/transports.md`, `advanced-topics/message-system/custom-messages.md`, `components/core/networkobject.md` and `basics/networkvariable.md`.

## Checks

Local Editor, batch Play Mode. This NGO package exposes no CLI audit command. The runtime preflight checked the registered prefab itself before spawning it. The disposable script and test asset were removed.

```
registered candidate has NetworkObject=True Nested count=1
Host=True Spawn=True Slot=7
consoleErrors=0 consoleWarnings=0
```

The last value came from a NetworkVariable<int> on a spawned NetworkObject. For the game, the host assigns slots and sends state to the existing actors using NGO messages. There is no second copy of the AI simulation on clients.

## Session model

Version 2.3.2 retains transport protocol 2118. Invites append the build version after an @ sign. The approval payload carries the four-byte room code followed by the UTF-8 game version. Hosts reject missing or mismatched versions before allocating a slot. All players must use the same release. The host also checks support for the selected district before admitting guests.

Two one-byte fields per actor carry lateral lean and vertical ducking. Each aligned frame occupies 64 bytes. The host records visible gestures and burst timing for each rival. Clients receive the resulting poses and the red armband flag. No input recordings are exchanged.

In a local Editor check, 120 snapshots with four humans and twelve bots each used 1,029 of the 1,152 available bytes. The receiver read both fields through the last actor. The replica applied the pose and returned the same quantized values on capture. Its capsule varied from 1.55 m to 1.86 m in the ducking test. This checks serialization and pose application in one process. Network latency and interpolation still need a multi-machine playtest.

Use the same LAN build for every participant. The original 2.1.1 release predates this protocol. The player hosting the match binds one selected private IPv4 address on UDP 27941. Clients enter that address and a four-digit room code, or paste an invitation. The room code prevents accidental joins. It provides no encryption. Play only with trusted peers on a private network.

The lobby accepts two to four humans. Choose all-human free-for-all, mixed free-for-all, or humans versus bots. The latter two allow up to 12 bots. The host sends the map, weather, bot difficulty and match limits. All players load the scene before the host signals the start. The host owns the bots, damage, spawn protection, respawns and match results. Clients provide motion and aim. The host associates each connection with a slot, checks shots and runs the existing weapon raycasts. The protocol assumes honest clients for movement and equipment.

Movement snapshots use unreliable sequenced delivery at up to 30 Hz. Reliable events carry the lobby, shots, hits, deaths, spawns, grenade blasts and broken objects. Per-life counters discard stale snapshots after a respawn. The local player moves immediately. Remote players use the existing third-person rig with AI decision-making disabled. Breakage is replicated, while minor debris and loose-body flight are local effects. Prop carrying is disabled for network play. The LAN menu leaves the match clock running. The host leaving closes the session.

## Regression checks

1. Run `Tools/Test-EncorePlayer.ps1 -FullArsenal` against the built player. Check for the transport DLLs, LAN methods, existing levels and weapon resources.
2. Start two copies. Reject an incorrect room code. Join with the correct code on the selected interface. Check that an unselected map loads on both peers.
3. In players-only mode, confirm zero AI, shoot the other player, check both scoreboards, respawn and end the round. Reopen the menu with Esc and confirm the timer still advances.
4. In mixed mode, check the host runs the bots and the guest only sees replicas. Repeat with four players and twelve bots. In co-op, shoot a teammate, break a door, eliminate a bot and compare the final team scores.
5. In solo and LAN modes, equip and enable a laser. Check sprint, tactical sprint and both reloads. The emitter follows the physical gun, including when pointed outside the camera view. Switch it off with L and verify that reloading does not turn it back on.
6. Start a mixed match on Harbor Depot. Compare the host and guest views of a Master rifleman at 8–16 m. Check lateral head movement, changes in stance, landing reversals, and transitions out of a slide. Verify that a bot that respawns or loses sight of the target returns to a neutral pose. Repeat at Recruit difficulty to check for a steadier stance.
