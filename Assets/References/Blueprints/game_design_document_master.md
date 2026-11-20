# CONVERGENCE: MIRROR 2051 — MASTER GDD & TCReI SPECIFICATION

## 1. HIGH CONCEPT
You are an AEGIS chassis pilot operating in a submerged Mar del Plata, Argentina, in the year 2051. You dive into tactical incursions, loot Abyssal Merovingian Powder and FQ Cores, fight the Omnios Swarm and the Bringer of Chaos, and extract before you die. If you die, you lose your loot. If you extract, you store it, craft in the Underground Hangar, and return stronger.
This is not a mindless shooter. It is *Dino Crisis* meets Extraction Survival and Psychological Horror. Every bullet counts. Every Parry counts. Every choice of "extract or risk it" matters.

---

## 2. CORE LOOP
* **Micro Loop (20 minutes):** Deploy $\rightarrow$ POI / Objective / Loot $\rightarrow$ Decision: Extract or Risk $\rightarrow$ Exfil $\rightarrow$ Rewards $\rightarrow$ Hangar Customization.
* **Session Loop (1 hour):** Complete 3 runs $\rightarrow$ Craft 1 component $\rightarrow$ Level up masteries.
* **Weekly Loop (7 days):** Complete contracts $\rightarrow$ Defeat Weekly Boss $\rightarrow$ Progress Season Pass.
* **Monthly Loop (30 days):** Defeat Monthly Boss $\rightarrow$ Unlock exclusive skin $\rightarrow$ Advance 2051 Lore.

---

## 3. DESIGN PILLARS
* **Stalking Horror over Jumpscares:** Enemies stalk you in silence for up to 30 seconds. You hear their breath; your heart rate rises.
* **Risk/Reward Decision:** You can always extract. Pushing further yields greater rewards but absolute loss on death.
* **Solo-Viable Balancing:** When playing solo, the game adapts (-30% enemy HP, -40% spawn rate, 1x Self-Res, AI Companion).
* **Fair, Non-P2W Economy:** Cosmetics are strictly visual. Catch-up loot protection activates if you lose 3 runs in a row.
* **Shareable Content:** Auto-clip generator captures 10-30s clutch moments for one-click sharing to TikTok/Reels/Threads with AEGIS watermark.

---

## 4. WORLD & NARRATIVE
* **Setting:** Mar del Plata, Buenos Aires, Argentina - 2051. A coastal city swallowed by the Abyssal Singularity.
* **Factions:**
  * **AEGIS:** Mecha pilots defending the coastal sector.
  * **Omnios:** Recon AI + Swarm targeting the metatronic network.
  * **Bringer of Chaos / Brigen:** Massive metatronic aberration manipulating gravity and dimensional rifts.
* **Key Lore:**
  * **FQ Core:** The primary power source of the AEGIS chassis. Overloaded during the Sacrifice Protocol.
  * **Merovingian Powder:** Alchemical material used as a coating to alter thermal dissipation and exhaust/plasma trail colors.
  * **2051 Time Mirror:** The chassis fuses into the mirror's core. Ending branches based on Neural Sync.
  * **Captain 11:** An obsessive boss who hunts you across runs until one of you is destroyed.

---

## 5. GAMEPLAY & SYSTEMS

### 5.1 Movement & Stealth
* **Crawl:** 10 dB noise, detected at 2m. Speed 1.2 m/s. Pure stealth.
* **Run:** 50 dB noise, detected at 25m.
* **Sprint:** 80 dB noise, detected at 40m.
* **Dash:** 6-10m depending on thrusters. 3s cooldown. Used to dodge and position for Critical Hits.
* **Wall Lean / Breach Crawl:** Squeeze through 60cm gaps. Accessible only to your pilot/chassis, excluding large enemies.

### 5.2 Combat ($Dino\ Crisis$ + Combos)
* **Parry:** Active on frames 3-7. Perfect Parry = 2s Stun + $3\times$ Critical Damage.
* **Kinetic Punishment Combos:** Weaving blocks and weak-point shots.
  * *Combo 1:* Tail Swipe $\rightarrow$ Stomp $\rightarrow$ Claw Rend ($3$-Hit / Knockdown).
  * *Combo 2:* Lunge Bite $\rightarrow$ Thrash $\rightarrow$ Finale ($5$-Hit / $3\times$ Bleed).
* **Rage Mode:** Triggered by 5 consecutive Parries (+50% Speed, +30% DMG for 8s).
* **Dual Wield:** Equip 2 weapons ($2\times$ DMG, -30% accuracy, lasts 6s). With *All-In*, damage scales to $4\times$.
* **All-In:** Wager all current loot on a single run. Successful extraction yields $3\times$ loot; death results in total loss.

### 5.3 Abyssal Ink (Glueball System)
* Defeated enemies drop residue. Meter fills 0-100% (+3% per normal kill, +10% Elite, +30% Boss).
* At 100%: **Metatronic Supershot** (clears enemy rows or instantly shatters Boss armor).
* **Glueball Ammo:** Ø 35mm, 1.2kg, 12 rounds, 2.5s reload. On impact: creates a Glue Field slowing targets by 60% for 4s in a 3.5m radius, dealing 180 base damage + 25 DOT/s for 5s.
* **Crafting Recipe:** $2\times$ Abyssal Ink + $1\times$ Resin Gel = $1\times$ Glueball (Max stack: 3.5).

### 5.4 40m Occlusion Field
* Volumetric fog restricts vision past 40m. Shadows appear at 10m; hostiles emerge at 3m. Holographic radar only pings waves when sprinting or firing.

### 5.5 Survival Resources
* **FQ Energy:** Drains outside pressurized zones (-5/s). Sustained exposure ($>20\text{s}$) drains -2 HP/s.
* **Oxygen:** Depletes in submerged *SS Alluvion* bulkheads outside air pockets.
* **Diegetic HUD:** Integrated directly onto the chassis and visor edges rather than floating in the center of the screen.

---

## 6. ENEMIES & AI

### 6.1 Swarm Taxonomy & Biases
* **Light Swarm:** Reacts to audio (0.9), low memory (0.2).
* **Recon Omnios:** High visual awareness (0.9), persistent memory (0.8).
* **Stalker:** Stalks for 30s before attacking (Audio 0.8, Proximity 0.9, Memory 0.9).
* **Elite:** Balanced pursuit profile; triggers relentless aggro upon taking damage.
* **Captain:** Coordinates flank maneuvers from peripheral rifts.
* **Golden Variant:** Spawns after $25+$ kills in a single run (+10% Crit vs Players, Soul Counter).

### 6.2 Stalking AI Finite State Machine (FSM)
$$\text{IDLE} \rightarrow \text{PATROL} \rightarrow \text{INVESTIGATE} \rightarrow \text{STALK} \rightarrow \text{HUNT} \rightarrow \text{ATTACK} \rightarrow \text{RETREAT}$$
* *Stalk:* Shadows player at 15m out of sight. Audio cues trigger false-positive turns.
* *Hunt:* Charges at 3.5 m/s with locked position memory (8s standard, 30s for Stalkers).

### 6.3 Boss Profiles
* **Omnios Vanguard (HP: 4,500):** Stationary enclaved defender. Low obsession rating.
* **Bringer of Chaos (HP: 25,000):** Map-wide hunter. 
  * *Phase 1:* Chaos Pillar Summons.
  * *Phase 2:* Void Slash Teleport (Parry frames 3-7 or take 200 HP damage).
  * *Phase 3:* Cataclysm Overdrive (Ink meteors across 40m fog). Weakpoint: Sigil Mask.
  * *Mutation (<50% HP):* Geometric morphing into multi-armed aberration.
* **Captain 11 (HP: 8,000):** Total obsession; awaits player at extraction points.
* **Stalker Boss (HP: 6,000):** Apex ambush predator with 30s stalking cadence.

---

## 7. CAMPAIGN STRUCTURE (10 WAVES)
* **Waves 1–5 (The Siege of Omnios Enclaves):** Submerged urban terrain with dynamic cover and 40m occlusion. Wave 5 Boss: *Omnios Vanguard*.
* **Waves 6–10 (The SS Alluvion Breach):** Submerged corridors and cargo bays where pressure and oxygen drain FQ energy. Wave 10 Boss: *Bringer of Chaos*.
* **The AEGIS Prime Sacrifice:** Following the defeat of the Bringer, the network collapses. Activating the Sacrifice Protocol overloads the FQ core, fusing the chassis into the 2051 time mirror.
  * *Sync <60% (Nigredo Ending):* Pilot survives without chassis.
  * *Sync 60-85% (Aegis Ending):* Trapped at the event horizon of a dimensional loop.
  * *Sync >85% (Secret Prime Ending):* Pilot fuses with the core, becoming the boss in New Game+.

---

## 8. UNDERGROUND 2 HANGAR & TCReI ASSETS
* **Platform Specs:** 360° rotating turntable (Ø 6.4m), hydraulic lift (0-4.5m), 6-axis robotic arms (2.1m reach, 350kg payload).
* **Loadout Categories:**
  * *Body Kits:* Helmet/Neural Visor, Pauldrons, FQ Chestplate, Grebs/Dash Thrusters, Ink Backpack.
  * *Weaponry:* Pulse Rifle, Thermal Shotgun, Rail Cannon, Parry Blades (each with 4 sub-sockets: Barrel, Scope, Magazine, Stock).
  * *Cores & Coatings:* 2 FQ Core slots + Merovingian Powder treatments.
* **TCReI Asset Pipeline (No heavy binary textures):**
  * `assets/hangar/shapes_catalog.json`: Primitives (BOX, CYLINDER, SPHERE), bevels, and thickness parameters. A C# binder (`AegisAssemblyBinder.cs`) procedurally deforms the base mesh.
  * `assets/hangar/paint_finishes.json`: Hex codes, Metallic, Roughness, Clearcoat, Iridescent parameters. Mathematical shaders generate Hex Camo, Warning Stripes, Rust Wear, and Golden Trim.
  * `active_aegis_loadout.json`: A compact 4 KB profile transmitted across P2P connections so peers dynamically rebuild your chassis.

---

## 9. DIEGETIC NEURAL HUD & TERROR COEFFICIENTS
* **FQ Bar:** Integrated into the dorsal spine (100-70% slow Cyan pulse, 70-30% Amber, <30% rapid red blink + smoke on overheat).
* **Ink Container:** Translucent 1.5L reservoir on arm/weapon; glows and vibrates at 100%.
* **Claustrophobia Coefficient ($0.0-1.0$):** Walls $<1\text{m}$ (+0.2), Ceiling $<2.5\text{m}$ (+0.3), Corridor $<1.8\text{m}$ (+0.3). At $0.6+$, stamina drains 30% faster and breathing amplifies. At $0.75+$, panic state triggers visual tunneling and accuracy penalties.
* **Heartbeat & Synapse Shader:** Dynamic BPM mapping ($60\text{ BPM}$ calm to $140\text{ BPM}$ panic) modulates chromatic aberration and field of view compression via Godot 4 audio-visual bus filters.

---

## 10. NETCODE P2P ARCHITECTURE (TCReI)
* **Protocol:** WebRTC / NAT Punchthrough with automatic host migration.
* **Compression:** Skips frame-by-frame coordinate syncing in favor of math seeds and inputs. Seed rotation every 256 packets + Delta Encoding achieves $\sim 70-80\%$ bandwidth reduction (Packet budget: $256\text{B} \rightarrow 48-64\text{B}$).
* **Tick Rate & Rollback:** 120 Hz tick rate with 2-tick rollback and 3-tick sync window, ensuring responsive Parries despite latency up to 80ms.

---

## 11. ROADMAP (UNTIL LAUNCH - JUNE 2027)
* **Setup (Nov 16–22, 2026):** C:/AEGIS/ file tree & base JSON configuration.
* **Vertical Slice (Nov 23 – Dec 15, 2026):** 1 level, 1 chassis, 1 weapon, 5 swarm types, 1 exfil point, mini-boss, 3-piece hangar.
* **Internal Playtest (Dec 16 – Jan 15, 2027):** PvE co-op, split-screen, ink mechanics, parry framework.
* **Production (Jan 16 – Mar 15, 2027):** Waves 1–10, 2 Bosses, SS Alluvion, NG+, Daily Runs.
* **Steam Page Live (Feb 1, 2027):** 60s trailer & wishlist targets.
* **Beta (Mar 16 – Apr 15, 2027):** 100+ player stress tests.
* **Polish & Cert (Apr 16 – May 15, 2027):** QA, localization, accessibility.
* **LAUNCH (June 2027):** Version 1.0 release.

---

## 12. DIRECTORY STRUCTURE (`C:/AEGIS/`)
```javascript
C:/AEGIS/
├── 00_GDD_AEGIS_TCReI.md  <-- Master GDD
├── project.godot
├── assets/hangar/shapes_catalog.json
├── assets/hangar/paint_finishes.json
├── active_aegis_loadout.json (4 KB)
├── ng_plus_manifest.json
├── aegis_black_market.json
├── events_config.json
└── blueprints/ (01-37 Technical Blueprints)
```