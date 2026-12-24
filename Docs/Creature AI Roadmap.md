# Creature AI roadmap

Status: **mostly built** (24 December 2026).

- Built: stages 1, 2, 3, 4 and 6, and from stage 5 day and night.
- Not built: weather, and shelter from it.
- Added since: walking without stops and climbing one leg at a time, life in the air (butterflies, flocks, hawks,
  dragons) and under the sand (Dunemaw), and the region Cinderpeaks.
- New code: `Species.cs` (the table of all kinds), `Soul.cs`, `Creature.Mind.cs`, `Creature.Acts.cs`,
  `Creature.Look.cs`, `Creature.Sky.cs`, `Creature.Sand.cs`, `Creatures.Wildlife.cs`. F3 shows what an animal thinks.
- Animals can hurt Wick now (`WickVitals.cs`): wolves in the dark, bulls that were hit, Stingtails, the Dunemaw and the
  Cindrake. How much is set under Danger in the settings; Peaceful turns it off. Wick cannot hurt animals.

The rest of this page is the plan as it was written before the work began.

## Goal
A living ecosystem, not NPCs following scripts. Animals have personality, needs, fears, friends and food, and natural
interactions with other species. Believable emergent behaviour matters more than a large number of scripted behaviours.

## Where we are now (own judgement, out of 10)
| Area | Score | Now | Missing |
|---|---|---|---|
| Moving and path finding | 7 | Around walls, up steps, solid bodies | Moving between land and water |
| Senses | 5 | Sight blocked by walls, hearing running | Smell, noises, noticing other species |
| Groups | 4 | Follow a leader, share alarm, play tag | Young, searching for lost members, hunting together |
| Memory and trust | 2 | Remember a hit for 60 seconds | Lasting trust, feeding, petting, saving |
| Personality | 2 | Differs by species only | Differences between individuals |
| Needs | 1 | Mossback eats and naps, only for show | Hunger, thirst, energy, sleep |
| Food chain | 0 | Nothing | Predators, health, death, bodies |
| Day, night, weather | 0 | Not in the game | Both |

Code today: `Creature.cs` (shared), `CreatureKinds.cs` (six species), `CreaturePaths.cs` (path finding),
`Creatures.cs` (spawning, solid bodies, groups).

## The brain
Utility AI chooses the goal; small state machines carry it out.
1. Senses notice food, danger, friends and noises.
2. Memory stores where, when and who.
3. Needs and personality score every goal (eat, drink, sleep, flee, hunt, play, explore).
4. The best score wins, with a small bonus for the current goal so animals do not keep changing their minds.
5. One table says who eats, fears or ignores whom, so a new species is mostly new data.

Players must be able to see why an animal reacts (theHunter's main lesson).

## Behaviour types wanted
- Friendly: approach, enjoy petting, build trust.
- Shy: nervous, hide, run, watch from a safe distance.
- Aggressive: defend territory, hunt, may attack the player.
- Neutral: avoid conflict, defend themselves.
- Curious: investigate objects, sounds, creatures and changes.

## Stages
1. **New brain:** needs (hunger, thirst, energy, fear, stamina), personality for each individual, memory, and a debug
   view showing why an animal chose something. Existing behaviour moves into it.
2. **Food chain:** health, bodies, plants that are eaten and regrow; herbivores, carnivores, omnivores, scavengers.
   Starts with one new predator and one scavenger. Stalk, chase, and every hunt can fail. Small animals hide,
   predators compete for territory and food.
3. **Groups:** herds, packs and families with young; protecting them, finding lost members, surrounding prey; resting,
   grooming, playing and competing together.
4. **Player and animals:** petting, feeding, trust that grows with time and is saved with the world, remembering good
   and bad treatment and dangerous places.
5. **Day, night and weather:** sleep, night hunters, shelter. Day, night and weather have to be built first.
6. **Living world:** far animals continue as simple records, so populations rise and fall.

## Speed target
30 full animals nearby for under 1 ms of AI per frame, hundreds of simple ones far away. Measure at every stage.
Measured on 24 December 2026: 3 to 6 animals cost under 0.1 ms per frame, not counting path searches (limited to
about 0.5 ms per frame) or drawing.

## Open decision
May aggressive animals hurt Wick? Suggested: yes, from stage 2, with clear warnings before an attack. Needs health and
recovery, which the game does not have.

## Sources
- Hytale: https://hytale.com/news/2026/2/npc-technical-rundown
- Minecraft: https://forge.gemwire.uk/wiki/Brains , https://minecraft.wiki/w/Wolf , https://minecraft.wiki/w/Warden
- theHunter: https://www.gamedeveloper.com/design/thehunter-call-of-the-wild---designing-believable-simulated-animal-ai
- Rain World: https://unity.com/blog/exploring-procedural-design-rain-world ,
  https://gamedeveloper.com/design/crafting-the-complex-chaotic-ecosystem-of-i-rain-world-i-
