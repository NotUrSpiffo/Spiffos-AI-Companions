# Spiffo's Valheim AI Companions 0.29.0
AI-powered companion conversation, natural-language orders and long-term memory
for Valheim, with English/Spanish/Russian language selection, Text-to-Speech (TTS)
voices, and Offline Companions Reborn 1.5.8 integrated.

Requires Valheim, BepInEx and an AI service. Voice input requires the Player2 app.
See the included README for installation, updating, and configuration.

## New Features (0.29.0)
- Party Status Panel (`F7` / `/party` / `/equipo` / `/отряд`): toggle a quick
  overview window showing every companion's current task, combat stance, combat
  role, prepared food stock, health, and home/location at a glance. Keybind is
  configurable via `[Conversacion] PartyPanelKey`.
- Combat Roles (`/role` / `/rol` / `/роль`): assign companions a dedicated
  combat specialization (`Auto`, `Tank`, `Ranged`, or `Magic`) via chat
  command, natural language, or the Character Editor. Ranged and Magic
  companions actively maintain distance, keep matching ammo and staves
  equipped, restock missing arrows/bolts from chests, and reposition when their
  shot is blocked.
- Ship Boarding Orders: ask companions directly in natural language to board
  or disembark nearby boats (e.g. "get on the boat", "everyone off the ship"),
  automatically picking free seats.
- Character Import & Export (JSON): export and import companion profiles
  (personality, instructions, combat role, TTS voice, and full visual
  appearance) as JSON files from the Character Editor (`Shift+Y`).
- Concurrent Chest Access: multiple companions can now open and use the same
  chest simultaneously without blocking or cancelling each other's tasks.

## Improvements & Fixes (0.29.0)
- Prepared Food Only: when companions look for food in chests on their own,
  they now only take prepared meals instead of raw cooking or brewing
  ingredients (berries, honey, vegetables, raw meats, etc.), and cap automatic
  food grabs to reasonable stacks.
- Smarter Chest Organization: tightened chest sorting rules with dedicated
  categories (including separate ammo, fuel, hides, and valuables) so
  companions do not dump scrap, arrows, or unrelated items into dedicated
  single-category chests (such as wood chests).
- Blast Furnace & Smelting Priority: smelting companions no longer get stuck
  hauling single coal drops while leaving blast furnaces empty. They now
  prioritize stalled or empty furnaces with available ore, pull full batches
  from the best-stocked chest instead of the nearest chest with one item, avoid
  wasting coal on empty furnaces without ore, feed freshly collected coal
  directly into furnaces that need it, and sort smelted outputs into matching
  chests.
- Farming Crop Spacing: fixed crop planting spacing for flax, barley, and all
  other crops to match Valheim's real grow-space and collider requirements,
  preventing crops from being planted too close together and showing "Needs
  more room to grow".
- Fishing Behavior: increased default fishing scan radius to 40 m; when no
  fish are found nearby, fishing companions now follow the player to search
  new waters instead of idling and sitting on the ground. Fixed erratic
  post-combat movement by cleanly clearing active floats, routes, and loot
  transitions, and preferring dry bank spots over deep wading.
- Cooking Orders: improved natural-language recognition for cooked fish dishes
  and prevented ordered cooking tasks from getting sidetracked by unrelated
  stations or brief chest contention.
- Combat Stance Persistence After Death: fixed an issue where companions dying
  repeatedly could lose their saved combat stance and remain stuck in Passive
  mode after respawning.
- Hand Equipment Visual Sync: fixed a visual bug where a companion carrying a
  two-handed weapon and a bow could appear holding both at the same time (one
  in each hand) after reloading a zone or portal.
- Dialogue Cleanup: fixed issues where the AI could occasionally include
  internal formatting tokens or words that broke immersion in companion
  dialogue and saved conversation history.

## Text-to-Speech (0.28.0)
- Independent TTS engine: companions can now speak their replies out loud
  using a TTS backend completely independent from [IA] Provider (dialog/actions):
  Player2, OpenAI (or compatible APIs), ElevenLabs, Local TTS servers
  (Kokoro-FastAPI, OpenedAI Speech, Piper HTTP, AllTalk, XTTS, LocalAI), or
  built-in offline Windows voices.
- In-game 3D spatial audio & playback: plays WAV, MP3, and OGG audio from
  the companion's position in the world (or 2D when SpatialAudio = false, or
  inside Player2 app with Player2PlayInApp = true).
- Per-companion voice selection: Character Editor (Shift+Y) now lets you
  toggle TTS, switch TTS providers, set a custom Voice ID/name per companion,
  and click "Test Voice" without resetting conversation history.
- /tts command (/voz in Spanish, /озвучка in Russian): toggle TTS, switch
  providers (/tts local, /tts openai, /tts player2, /tts windows, /tts elevenlabs),
  set global voice (/tts voice <id>), or test (/tts test).
- Multiplayer support: optional [TTS] SpeakOtherPlayersCompanions plays
  heard lines from other players' companions when ShareSpeech is enabled.

## Fixes in 0.27.5
- Ammo warnings: a companion could keep saying it was out of arrows while
  carrying plenty. It checked the first bow or crossbow in its pack instead
  of the one it shoots with, so a spare crossbow without bolts was enough,
  and bolts were always called arrows. It now checks the weapon in its
  hands and every other bow or crossbow it carries, as combat does, and
  only asks for ammo when none of them has any. When hunting it takes the
  best bow that has arrows for it. The log names the weapon and the ammo
  carried ([Equipo] ... sin munición).
- Weight: the "my pack is heavy" chatter, and the AI's "pack is full"
  note, started at a weight of 298 whatever the companion's real limit, so
  with a Megingjord or a higher MaxCarryWeight it complained far too early.
  Both now use the companion's carry limit.
- Reacciones > Needs = false now also keeps needs out of what the AI is
  told when it speaks on its own initiative.
- Containers that are part of a bigger piece, like the Storage of
  Therzie's Armory: companions did not take anything out of them, ore for
  the smelter for example. They now use them like any other chest. The log
  says why a container is skipped ([Chests] Not using ...).

## Fixes in 0.27.4
- Reviving by name: you can now ask in chat ("revive Roxy", "Darkness,
  go get Roxy"). Before, it only worked while looking at the tombstone.
  The companion given the order walks to the dead companion's tombstone,
  up to 150 m away, and revives it there with its gear. Without a name it
  goes to the nearest one.
- Reviving in autonomous mode: when a companion dies, the nearest free
  companion goes to revive it on its own once no enemy is left within
  25 m of the tombstone, and a chat line says so. It looks for tombstones
  within 60 m every 10 seconds.
- Tombstones of another player's companions are no longer looted or
  revived.
- Farming: a companion could loop between storing the harvest and taking
  seeds back out of the chest, with turnips for example. Crops that a farm
  zone is set to plant now count as seed, so the companion keeps them.
- Hunting: a companion that killed its prey went straight for the next
  animal instead of picking up the meat. With Follow on it hunts up to
  40 m from you, plus 15 m of chase, but it gave up the pickup when the
  body lay more than 30 m from you. Prey it went out to hunt is now picked
  up as far as it chases, even with Auto Pickup off in the wheel, and
  having no free slot no longer stops it before the meat drops, since the
  meat can still stack. The log says why a pickup was left
  ([Loot] Stopped at what ...).

## Fixes in 0.27.3
- Storing at home: what a companion unloads when it comes home from
  fishing, hunting or following you now goes to a chest that already holds
  the same item or the same type (food, ore, wood, stone, gear, trophies).
  Before, it went to the nearest chest with room, so scrap or arrows could
  land in a chest of wood. With no matching chest it uses an empty one, or
  one that already holds a mix. It never uses a chest that holds a single
  type or a single item of something else: it keeps the items and says no
  chest fits, so an empty chest near home solves it. Leftovers follow the
  same rule; gathered items and harvests still fall back to the nearest
  chest so the job goes on.
- Cooking: an order for one food no longer starts mead bases or fills the
  fermenter on the side. The AI is told the exact in-game name of what will
  be cooked, so it stops inventing names such as "roasted deer meat".
  Between two cooking stations that can take the same food, the one with
  more free slots wins, and on a tie the iron cooking station. The log says
  why a station is skipped ([Cook] Not using the ...).
- Mining in dungeons: companions ordered to mine a muddy scrap pile aimed
  at the terrain outside the dungeon and stood there without hitting it.
  They now aim at the pile, and skip parts stuck inside walls or under the
  floor.
- Silver: a vein uncovered by digging counted as buried, because its top is
  level with the pit or only shows on one side. A part now counts when the
  ground right beside it is lower than its top.
- Soft tissue: can now be ordered ("mine 10 soft tissue"), and the rocks
  that give it count as ore.
- Strong enemies: a companion's armor was read as 0, so weak enemies such
  as greydwarfs could be judged too strong for a companion in iron gear.
  The armor it wears is now used. A companion also fights an enemy judged
  too strong once that enemy has someone of the group within reach of its
  attack: before, this only applied within 6 m, so against a drake a
  companion kept drawing the bow without shooting.
- Smelting: companions look for smelters, kilns, furnaces and chests up to
  40 m around them (was 25 m). [Smelting] Range in
  Maddhattr.OfflineCompanionsReborn.cfg changes it.

## Changes in 0.27.2
- Sharing in /freetalk: when companions talk among themselves, the one
  answering can hand the other items from its backpack, such as arrows,
  food or potions. Nothing makes it share: it decides as its character
  would, by how it gets along with the other and what they have lived
  through, and it may refuse, haggle or give less. A chat line says what
  was handed over, and both remember it.
- Farm zones: a companion with no farm zones of its own now uses the ones
  set on your other companions. Alt + Z opens the zones of the companion
  nearest to you, and its name now shows at the top of the editor. Tilled
  ground outside the zones is only used when no zones are set at all, so a
  companion no longer plants on tilled ground by the door while your zones
  sit elsewhere.
- Reviving: telling a companion to use a dead companion's tombstone now
  revives that companion at its tombstone instead of looting it.
- Gathering: an order for one item, such as fine wood or core wood, now
  keeps the item you named even if the AI picked another, and the
  companion only goes for trees or rocks that drop it.
- Far from the player: Valheim only runs the area around you, and its edge
  can be as close as 64 m. Gathering and hunting no longer pick trees,
  rocks, prey or search spots near that edge, prey that runs toward it is
  let go, and an order with a target amount waits instead of running out
  while the companion is out of that area. Companion animations also keep
  playing at a distance.
- Hunting: companions skip prey they consider too strong for them, start
  sneaking from 32 m (was 20 m) so deer do not see them first, and a hunt
  with no amount ends with a summary of what they brought back.

## Fixes in 0.27.1
- Farming: storing the harvest in a chest no longer freezes the game.
  When the companion carried anything it was not going to store, such as
  the crops it keeps as seed, the store loop never ended and Valheim
  stopped responding right after "Opened output chest".
- Shared chests: when two companions store things in the same chest at
  once, the second one now waits its turn (up to 8 seconds) instead of
  picking another chest or giving up. Before, the harvest, smelted metal,
  leftovers or gathered items could end up in the wrong chest, and a
  deposit order was cancelled. A chest you have open yourself is still
  left alone.
- Tombstones: a companion that died with an empty inventory, and had no
  earlier tombstone left, got a tombstone that said to hold E to revive it
  but did nothing, and its map pin vanished. That tombstone now gets its
  own ID, and tombstones already left like that can be used to revive.

## Companions together (0.27.0)
- Hair colour: the companion creator has natural tones from grey and
  platinum through blonde, ginger and auburn to black, and a new Hair Dye
  bar with rainbow colours. At the far left of that bar there is no dye.
- Orders for several: when you speak to several companions at once
  ("Roxy and Darkness, ...", "everyone", "marquen esta casa"), the others
  answer too after the first, instead of only one of them replying. The
  order is still carried out once.
- /freetalk: companions can talk among themselves. When one speaks,
  another nearby may answer, or stay quiet. Off by default; [Charla]
  MaxTurns sets how many answers follow in a row (default 2). Each answer
  uses AI credits.

## Russian translation (0.26.3)
- Russian joins English and Spanish, added at a player's request: mod
  texts, AI prompts, Reborn menus and speech, chat commands such as
  /помощь and /язык, and orders such as «за мной» or «стой». Auto picks it
  when Valheim is in Russian. Feedback from Russian-speaking players is
  welcome.
- The translation was reviewed before release: terms follow Valheim's own
  Russian names (Бродильная бочка, Молот, Пропашник), tool descriptions
  for the AI say the same as in English and Spanish, and Russian words with
  «й» or «ё», such as «домой», match what the player types.

## Chest sorting (0.26.2)
- Smelted metal goes to the chest that already holds it, even with two
  smelters running. Before, tin could end up in the nearest chest, and from
  then on that chest kept getting it. Between two matching chests, the one
  holding more of that metal wins.
- Honey, other leftovers, gathered materials and harvested crops go to a
  chest with the same item or, failing that, to the one with the most items
  of the same type: food, ore, wood, stone, gear or trophies. Items from
  other mods fall into their type from the game's own data.
- Mining: a companion that ends up standing on top of an ore rock without
  hitting it now steps down and mines from the ground, instead of shuffling
  on top of it.

## Therzie's mods (0.26.1)
- Works alongside Therzie's Warfare, Monstrum and Armory. Without them,
  nothing changes.
- Gather orders: the AI can also ask companions for 10 pelts and meats from
  Therzie's prey (fox, razorback, black and grizzly bear, rotting elk and
  lox), using the name the game shows.
- Skills: skills added by other mods, such as Warfare's throwing skill, are
  listed when you ask about a companion's skills.
- Places: the altars of Asmodeus, Svalt and Vrykolathas, and the vegvisirs
  that point to them, are named while exploring.
- Mini-bosses: defeating Asmodeus, Svalt or Vrykolathas gets a comment and a
  memory, like a boss.
- Spanish texts now use neutral Spanish.

## Multiplayer Update (0.26.0)
- Shared speech: what your companions say is shown to other players who have
  this mod, as a speech bubble over the companion and as a chat line, only
  within the normal talking distance of Valheim's chat. Players further away
  see nothing. What you type to your companion is not sent, and neither are
  the mod's own notices. Each player chooses for their own companions with
  [Multijugador] ShareSpeech in SpiffoAiCompanions.cfg, on by default.
- Other players: the AI is told which other players are within 60 m of the
  companion, up to 5, with their name, distance, whether they are badly hurt
  and what they hold in their hands. The companion recognizes them and can
  talk about them, but it only takes orders from its own player.

## Fixes in 0.25.8
- Stone: an order to gather stone now picks up loose stones when the companion
  has no pickaxe. Before, Reborn stops picking up loose stones once anyone has
  a bronze-or-better axe or there is a forge nearby, so the companion found
  nothing to do and the order ended with 0 stone. With a pickaxe it still
  mines rocks.
- Multiplayer: a companion that walks while its model is still seated is stood
  up. In multiplayer the game that runs a companion can change to another
  player's; if that happened while it was seated, nobody stood it up and other
  players saw it sliding around seated. The game that runs it stands it up for
  everyone; other games fix it on their own screen. Companions seated on a ship
  are left alone. Each fix writes a [Sentado] line to the log.

## Changes in 0.25.7
- Stuck at work: a companion chopping or mining that goes 20 seconds without
  swinging, hitting or moving (outside combat and while not catching its
  breath) leaves that target for a while and looks for another. The log gets
  a [Recoger] line describing its state, to find out why it stopped. Seen in
  game: a companion standing on a copper deposit stopped working with no
  pickaxe in hand, and Reborn logged nothing.
- Companion limit: a world can hold at most 5 companions, counting those
  waiting to revive and those dismissed. Summoning or buying a sixth is
  refused with a message, and no coins are taken. In multiplayer, a guest
  only counts the companions loaded near them.

## Fixes in 0.25.6
- Combat: a companion attacked while holding a pickaxe, hammer or fishing rod
  now switches to a melee weapon (or the bow, or fists if it has neither).
  Before, in the ranged stance with the enemy close, it kept the pickaxe and
  could only block.
- Mining: parts of a rock that can only be reached by swimming are skipped,
  and so are rocks with no other parts. Before, copper and tin veins in lakes
  made the companion swim to them, unable to mine, until it ran out of stamina.

Package includes the supplied DLL, source, example configurations, Spanish
translations, third-party notices and the complete Reborn MIT license.