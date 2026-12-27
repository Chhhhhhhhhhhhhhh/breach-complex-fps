================================================================================
                        IRON KILLHOUSE  /  ENCORE  2.3.1
                       by IronKillhouse Studio
================================================================================

A tactical first-person CQB & environmental destruction shooter built on
Unity 6 (URP). Extract `IronKillhouse.exe` alongside `IronKillhouse_Data/`,
`MonoBleedingEdge/`, `UnityPlayer.dll`, and `dstorage.dll`, then double-click
`IronKillhouse.exe` to play.

Check for updates in the main menu. Keep EncoreUpdate.exe next to the game.
Settings lets you turn automatic checks off. Manual checks remain available.
Choose Download update to see progress in the game. Pause, resume or play
while the download continues. Once the files are verified, choose Restart
and update to install silently and relaunch, or choose Restart later.
If installation is interrupted, close the game and run EncoreUpdate.exe.

--------------------------------------------------------------------------------
1. GAME MODES
--------------------------------------------------------------------------------
  * LAN PLAY (局域网联机)   2–4 players
    Use the same game version on a trusted IPv4 network. The host picks the
    map, weather and FFA limits, then selects LAN play and creates a room.
    Pick the correct local adapter if multiple addresses are available.
    Friends join with the host IP and four-digit code or paste the invitation
    with Ctrl+V. The host starts when everyone has joined. No mid-round joins.
    Players only, mixed free-for-all and co-op against AI are available.
    Mixed and co-op allow 1–12 host-run bots. All weapons are available.
    Co-op counts team kills and blocks friendly fire. With both limits off
    the first player or team to 25 wins. Esc opens a menu without pausing.
    Carrying loose objects is disabled online. Grenades and breaching work.
    The room closes when the host leaves. The host uses UDP port 27941.

  * CIRCUIT (信标竞速)
    Pick a map and weather, then follow the blue line through eight gates.
    Movement starts the clock. Pause stops it. Race against your fastest
    recorded trail, shown in amber. Each map has its own local best.
    Target times for an S grade are 26s, 43s and 21s in map order.

  * LOBBY (主菜单)
    Tab cycles modes. 1, 2, 3 or Left/Right select a map. Enter starts.
    F12 saves a PNG in the Screenshots folder under your Encore profile.
    Play at sundown, in daylight or in showers. Saves and preferences are
    kept separately under Iron Killhouse Encore.

  * FREE-FOR-ALL (FFA / 自由大乱斗)
    0 to 16 tactical AI combatants fighting across destructible multi-lane
    compounds. Configure Kill Target (15 / 25 / 50 / Endless), Bot Count, and
    Armory Mode (Economy with kill credits or Full Arsenal). Includes live
    [Tab] scoreboard, tie-aware Match Draw & Victory/Defeat After-Action Report,
    and per-map Personal Best records.

  * FIGHTING BOTS
    Bots follow up on stationary targets. Higher difficulties learn repeated
    peeks and regular strafe reversals from visible movement. Change your
    timing or switch exits to break their prediction. Watch for shoulder
    feints, wide swings and jumping peeks at the edge of cover. Listen for the
    scrape of a sliding bot cutting diagonally toward you in a close fight.
    At close and medium range, Veterans sometimes duck or sidestep while
    firing. Elites can reverse into a second jump. Masters mix three or
    four hops with sharp cuts, head movement and jumps out of a slide.
    Eliminate the same opponent twice within 75 seconds and look for red
    armbands. Your rival can copy a sequence of moves it saw you use,
    including slide direction, a reverse jump, a crouch or a lean.
    Recruits copy one move and Masters can chain four. Listen for your
    burst rhythm too. You can bait a predictable move and punish it.
    All LAN players need this build to see the new poses in sync.

  * KILLHOUSE TACTICAL CLEAR (战术清剿计时)
    Precision timed room-clearing course across 4 sectors per map. Eliminate
    hostile squads, breach soft walls, and protect non-combatant hostages.
      - Headshot & Soft-Wall Breach Time Bonuses (-1.5s / -1.0s)
      - Hostage Hit Penalty (+5.0s)
      - Par-Time Medals (S / A / B):
          Breach House   : 52s / 72s / 98s
          Harbor Depot   : 68s / 92s / 122s
          Iron Killhouse : 42s / 58s / 78s

--------------------------------------------------------------------------------
2. MAPS (ALL 3 FULLY DESTRUCTIBLE)
--------------------------------------------------------------------------------
  1. BREACH HOUSE (破坏工坊)       — 72m x 72m two-story tactical compound with
     25 timber-framed breachable soft walls, kickable doors, glass, propane
     tanks, and GPU-baked global illumination.
  2. HARBOR DEPOT (7号港务货场)     — 112m x 112m three-lane port logistics yard
     featuring guard towers, a two-story freight hall, shipping-container lanes,
     and coastal industrial skyline.
  3. IRON KILLHOUSE (钢铁杀戮屋)    — Compact daylight tactical training course
     with elevated steel catwalks, cover baffles, and vaultable barriers.

--------------------------------------------------------------------------------
3. ARSENAL & 3D LOADOUT WORKSHOP
--------------------------------------------------------------------------------
  3-Slot Carry: [1] Primary  |  [2] Secondary  |  [3] Sidearm
  Customize per-weapon Optic, Muzzle (Standard / Suppressor / Compensator),
  Underbarrel (None / Vertical Grip / Tactical Laser), and Reticle Color in
  the interactive 3D Loadout Workshop before deployment, or resupply mid-match
  at world-marked [F] Armory Stations. Buy with [2] through [9] and [0].
  [9] selects the Chigurh and [0] selects the Oryx. The Chigurh has a fixed
  integral suppressor. Choose Full Arsenal to deploy with your selected kit.

  Weapons:
    * TR15 — 5.56mm Modular Assault Rifle (Full-Auto / Semi)
    * AK105 — 7.62mm Heavy Assault Rifle (High Wall Penetration)
    * MKR9 — High-ROF Close-Quarters Submachine Gun
    * Herrington 11-87 Police — 12-Gauge Pump Shotgun (Interruptible Shell-by-Shell Reload)
    * Herrington 11-87 Chigurh — Integrally suppressed, 6 shells
    * Oryx SRM-12 — Bolt-action rifle, 5 rounds, 4x/8x scope
    * MX68 — 75-Round Belt-Fed Light Machine Gun
    * Mk14EBR — .308 Marksman Rifle (Dual-Render 3D PiP 4x / 8x Scope)
    * WK-11 Viper — .45 Tactical Sidearm
    * R08 — .50 Heavy Revolver-Class Handgun

--------------------------------------------------------------------------------
4. DEFAULT CONTROLS (ALL 24 KEYS REBINDABLE IN SETTINGS -> KEYBINDS)
--------------------------------------------------------------------------------
  Core Movement & Combat:
    W / A / S / D       Move
    Left Shift          Tactical Sprint  |  Hold Breath (Sniper Scope)
    Left Ctrl / C       Crouch & Tactical Slide
    Space               Jump & Low-Barrier Vault
    Left Mouse (LMB)    Fire
    Right Mouse (RMB)   Aim Down Sights (ADS; Hold/Toggle in Settings)
    R                   Reload (Sprint-compatible; LMB interrupts 11-87 reload)
    V                   Melee Strike & Soft-Wall Bash
    G                   Frag Grenade (Hold to cook; overcooking detonates!)

  Weapons & Tactical Actions:
    1 / 2 / 3           Primary / Secondary / Sidearm Slot
    Mouse Wheel / X     Cycle Equipped Slots / Quick-Switch Last Weapon
    Q / E               Lean Left / Lean Right (E also grabs/throws props)
    H                   Toggle Tactical Stance (requires Tactical Laser)
    L                   Toggle Tactical Laser
    B                   Toggle Fire Mode  |  Switch Sniper 4x / 8x Zoom
    I                   Inspect Weapon
    F                   Open Armory / Pick Up Ground Weapon / Kick Door
    T / Backspace       Drop Current Weapon (keeps ammo & attachments)

  Interface:
    Tab                 Live Scoreboard
    F1                  Toggle Full Controls Reference Card
    Esc / P             Pause Menu & Settings (Audio / Graphics / Keybinds)

--------------------------------------------------------------------------------
5. PERFORMANCE, DISPLAY & LAUNCH OPTIONS
--------------------------------------------------------------------------------
  * Smart Frame Rate Guard: Gameplay defaults to 120 FPS (adjustable in
    Settings: 60 / 90 / 120 / 144 / VSync / Unlimited). Menus, Loadout, Pause,
    and Post-Match screens automatically cap to 60 FPS (30 FPS unfocused) to
    keep GPU power & thermals cool.
  * Quality Presets: Low / Balanced / Ultra (applied live without restart).
  * Audio Mixing: Independent Master, SFX, Music, and Ambience sliders.
  * Bilingual UI: Switch cleanly between English and Simplified Chinese.
  * Command-Line Display Overrides (Windows Standalone):
      IronKillhouse.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 1
      IronKillhouse.exe -screen-width 1600 -screen-height 900  -screen-fullscreen 0

--------------------------------------------------------------------------------
6. LICENSE & CREDITS
--------------------------------------------------------------------------------
  * Source Code & Original Assets: Dual non-commercial license — see LICENSE.txt
    (PolyForm Noncommercial 1.0.0 for code; CC BY-NC-SA 4.0 for original assets).
    Commercial use or redistribution is prohibited without written permission.
  * Third-Party Open Assets: CC0 textures, skyboxes, models, and audio credits
    are documented in THIRD_PARTY_ASSETS.md.
================================================================================
