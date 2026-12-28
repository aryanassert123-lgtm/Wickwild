# The Living Kingdom: plan

Status: **stages 1 (people), 2 (daily life) and 3 (roads and bridges) are in the game, the rest is a plan** (28 December 2026). Stage 4 (economy) is there too:
coins, wages, prices that follow the store, and a shop window. Crime and law are there as well.
Real danger (raids, wounds,
death), life over time (one day is one year) and travel (traders, carts, bandits on the roads) are there too.
Next, in this order: weather, real conversations. Measured: 128 people in a city cost
about 3 ms per frame, because the graphics card moves the bodies.

## 1. The idea in short

Every city has a king. Villages and towns around it belong to that king and pay taxes. People live there: they have a
home, a job, a family, feelings and a memory. Farmers grow food, smiths make swords, traders carry goods from city to
city over roads and bridges. Bandits in the camps rob them, and guards and armies fight back. All of this goes on by
itself. The player walks into the middle of it and can change it: help, trade, steal, fight, love, lead.

**Five rules for every decision**
1. **You can see why.** If bread is expensive, there is a reason you can find: a burnt farm, a robbed cart.
2. **Everything is connected.** No system stands alone. Bandits change prices, prices change moods, moods change people.
3. **People first.** Everybody has a name, a home and somebody they care about.
4. **The player matters, but the world does not wait.** Things happen without you too.
5. **It stays fast** on a normal PC. That is part of the design, not something for later.

## 2. What we have, and what was measured

| Thing | Now |
|---|---|
| Places on a map of about 10,500 x 10,500 blocks | 48 cities, 68 towns, 73 villages, 138 camps |
| Villages and towns with a city within 1,500 blocks | 136 of 141 |
| Links from a town to its 3 nearest neighbours | 393 on the same land, 174 over open sky |
| Way to a neighbour | about 610 blocks in the middle, 1 to 2 minutes of running |
| Width of the gaps in the sky | 64 to 416 blocks, about 150 in the middle |
| Cost of people in a city (not tuned yet) | 25: +3 ms, 50: +10 ms, 100: +20 ms per frame |

**Models that are downloaded already** (KayKit, CC0, free for everything): Knight, Barbarian, Mage, Rogue and Hooded Rogue,
and 4 skeletons. All stand on the same skeleton as Wick, so every animation fits everybody. 76 animations each, among
them walk, run, sit, lie down, sleep, cheer, pick up, use, throw, block, sword, axe, bow, magic, hit and death. Swords,
shields, axes, bows, staffs, books and mugs are separate. Heads, hats, capes, bodies and arms are separate too, so they
can be mixed and coloured.

## 3. The map: kingdoms, roads and bridges

### 3.1 Who belongs to whom
```
King (city)
 |- Mayor (town)      pays taxes, sends goods, gets guards
 |- Elder (village)   pays with food, gets protection
 `- Watch posts       on roads and bridges
Bandit chief (camp)   belongs to nobody, lives off the roads nearby
```
- Every village and town belongs to the city that is nearest by road. The few without one are **free villages**.
- Each kingdom has its own **colour, banner, name and character** (rich, warlike, religious, trading, poor).
- Borders are where the way to two cities is equally long. A border stone and a sign stand on the road.

### 3.2 Roads
- Roads between places are real blocks: earth to villages, stone between cities.
- They go around mountains and steep places, with signposts at crossings that show name and distance.
- Along them: lanterns, resting places, watch towers, broken carts, small shrines.

### 3.3 Bridges over the sky
| Gap | Bridge |
|---|---|
| up to 90 blocks | Rope and plank bridge, narrow, swings a little |
| 90 to 220 blocks | Stone bridge on arches, with towers at both ends and floating rocks as pillars |
| more than 220 blocks | Later: a sky ferry (balloon) that leaves at fixed times |
- Animals, people and carts can use them. City bridges have a **gate and a toll**.
- Bridges are the places everybody must pass, so bandits wait there and guards stand there.
- A bridge can be destroyed in a war and is built again if the kingdom has wood, stone and gold.

## 4. The people

### 4.1 How many
| Place | People | Who |
|---|---|---|
| Camp | 6 to 12 | Chief, fighters, archer, scout, cook |
| Village | 18 to 30 | Elder, farmers, hunter, woodcutter, miller, children, 1 or 2 watchmen |
| Town | 50 to 70 | Mayor, baker, smith, carpenter, innkeeper, merchants, guards, families |
| City | 110 to 160 | King, queen, heirs, knights, 20 to 30 soldiers, traders, all crafts, beggar, bard, thief |

### 4.2 Jobs (24)
- **Food:** farmer, shepherd, fisher, hunter, miller, baker, cook, brewer
- **Things:** woodcutter, miner, smith, carpenter, weaver, potter
- **People:** innkeeper, merchant, travelling trader, healer, teacher, bard
- **Power:** guard, soldier, knight, ruler

### 4.3 How they look different
- Mixed from the parts we have: 4 bodies with arms and legs, 5 heads, 3 hats and helmets, 4 capes. With about 8 skin
  tones, 10 hair colours and the colours of their kingdom that gives thousands of combinations. The basic shapes repeat,
  so more free heads and clothes are the first thing to look for.
- Size: children are 60 to 75 % as big with larger heads, old people bend a little and walk more slowly.
- Tools in the hand show the job: hoe, hammer, basket, broom, spear.
- **Missing in the free pack:** a real crown, dresses, aprons and tools for the farm. We look for matching free pieces
  first; the hammer, axe, hoe and shovel are already in our Survival Kit.

### 4.4 Names and families
- First name, family name, age, parents, partner, children. Families share a house.
- Every person comes from the seed of the map: the same person lives in the same house every time you come back.
  Only what changed is saved.

## 5. Life, feelings and love

### 5.1 A day
| Time | What |
|---|---|
| 6 | Wake up, wash at the well, breakfast |
| 7 to 12 | Work. Children: school or play |
| 12 | Lunch, talking on the square |
| 13 to 17 | Work, shopping, market |
| 17 to 21 | Tavern, family, music, walks of couples |
| 21 to 6 | Sleep. Guards change shift, thieves come out |

Rain, danger, festivals, illness and love change the day. On market day everybody goes to the square.

### 5.2 Needs
Food, rest, safety, company, money and fun. They fall slowly, and the most urgent one decides what somebody does next. This
is the same kind of brain our animals have already, made larger.

### 5.3 Feelings and character
- **Feelings now:** happy, sad, angry, afraid, in love, proud, jealous, grieving, bored, thankful. They are shown on the
  face, in the way of walking, in a small sign above the head and in what people say.
- **Character for life:** brave or shy, kind or greedy, hard-working or lazy, honest or sly, warm or cold.
- **Memory:** everybody remembers up to 12 important things: who helped, who hit them, who died, who gave a gift. Strong
  memories fade slowly. People **tell each other**, so news travels, and goes to other towns with the traders.

### 5.4 Love, couples and children
1. Two adults who meet often and suit each other become friends.
2. They look for each other, bring flowers, walk together in the evening.
3. They marry: a feast on the square, and they move in together.
4. After some time a child is born, grows up over game days, plays, learns the job of a parent and leaves home.
- Couples argue and make up. Somebody can be turned down, and is sad.
- If somebody dies, the family grieves, wears dark colours and visits the grave.
- This is kept warm and simple: holding hands, hugs, hearts, flowers.

### 5.5 Reactions to the world
- **Night:** lanterns are lit, doors close. **Rain:** they run inside.
- **Dragon or wolf:** bells ring, people flee into houses, guards run there.
- **Fire or theft:** they shout, carry water, call guards.
- **Things you do:** building in their garden, breaking things, showing a weapon, giving a gift, jumping on tables.

## 6. The economy

### 6.1 Goods (32) and how they are made
```
Field   -> grain  -> mill -> flour -> bakery  -> BREAD
Field   -> barley ---------------> brewery -> ALE
Sheep   -> wool   -> weaver -> cloth -> tailor -> CLOTHES
Cows    -> milk   -> dairy -> CHEESE          Hunter, fisher -> MEAT, FISH -> cook -> MEALS
Forest  -> logs   -> sawmill -> planks -> carpenter -> FURNITURE, CARTS, BOWS
Mine    -> ore + coal -> smelter -> iron -> smith -> TOOLS, SWORDS, ARMOUR
Quarry  -> stone  -> mason -> BUILDINGS, WALLS, BRIDGES
Clay    -> potter -> POTS          Herbs -> healer -> MEDICINE
Crystal, amber, glowcap, magma stone, dragon scale -> jeweller, mage -> LUXURY, MAGIC
```
- **Every region has something special,** so trade makes sense: Frostfell has fur and iron, Sunflats glass and spice,
  Glowmere medicine and glowcaps, Emberwood amber and ale, Puffwood grain and wool, Cinderpeaks magma and dragon scale.
- **Tools matter:** without tools a farmer harvests half. No iron means less bread some weeks later.

### 6.2 Money and prices
- Coins: copper, silver and gold (100 : 10 : 1).
- Every place has a **store** for each good. The price follows from it:
  `price = normal price x (what is needed / what is there)`, between a third and four times the normal price.
- People earn wages, pay rent and tax, and buy food. The poor buy less, so shops notice.
- Every shop has an owner, opening hours, shelves you can see, and only sells what is really there.

### 6.3 Farms
- Fields of real blocks around villages: grain, barley, carrot, pumpkin, flax and glowcap.
- Ploughing, sowing, watering, growing in 4 steps, harvest. People really do it, and the player can help or have a farm.
- Animals in pens: our own animals (Woolly, Mossback, Hoplet) as sheep, cows and hares.

### 6.4 Taxes
Villages send a tenth of the harvest, towns pay gold. The king uses it for soldiers, walls, bridges and feasts. Taxes that
are too high make people angry, up to a revolt. Taxes that are too low leave the kingdom weak.

## 7. Traders on the road

- **Caravans:** a trader, 1 or 2 carts, 2 to 4 guards. They buy where it is cheap, sell where it is expensive and choose
  the way themselves.
- They really walk: over roads, bridges and through gates. They camp at night and tell news in the tavern.
- **Pedlars** go alone from village to village with small things and rare stuff.
- If a caravan is robbed, the goods are missing. You can feel that in the next city. The bandits sell them cheaply.
- The player can trade with them on the way, travel along, protect them, rob them, or own a caravan.

## 8. Bandits

- **Every camp has a chief,** a name, a character and a store of stolen things.
- They watch the roads nearby, choose weak victims, set ambushes at bridges and flee when they lose.
- Strong camps attack villages at night, steal food, sometimes take somebody away. Weak ones hide.
- Camps **grow** with success and with people whose village was ruined. Beaten camps stay empty for a while.
- You can fight them, pay them, trade, free prisoners, or join them. Chiefs have a price on their head.

## 9. Kings, armies and war

### 9.1 The king and the court
- The king decides once a day: taxes, soldiers, building, peace or war, depending on character and gold.
- Throne room in the keep, with queen, heirs, adviser, captain and guards. On some days anybody may come and ask.
- If a king dies, the heir follows. Without an heir there is a fight for the throne.

### 9.2 Relations between kingdoms
Friends, neutral, rivals, at war. Changed by trade, marriage of heirs, broken promises, border fights and the player.

### 9.3 Defence and war
- **Guards** patrol on fixed ways, stand at gates, check at night, arrest thieves, fight animals and bandits.
- **When there is an alarm:** bells, gates close, archers go to the wall, villagers go inside or grab a pitchfork.
- **Armies** gather, march over the roads with banners and besiege. The siege engines in our castles are used.
- Fights in view: up to about 30 soldiers at once. Large battles far away are calculated.
- A captured village changes its banner and pays the new king. Walls and houses show damage and are repaired.

## 10. What the player can do

- **Trade:** buy cheap, sell dear, fill a shortage, open a shop.
- **Work:** harvest, deliver, build, hunt, protect. Pay in coins and reputation.
- **Tasks that come from real needs:** "The mill has no wood", "My son did not come home", "Wolves take our sheep". No
  invented tasks: if nobody needs wood, nobody asks for it.
- **Reputation** in every place and with every kingdom: stranger, guest, friend, hero, or thief, wanted, enemy. It changes
  prices, greetings, open doors and whether guards attack.
- **Crime:** stealing, hitting or breaking in counts only if somebody **saw** it. Then: fine, prison, or a price on your head.
- **Friends and love:** talk, gifts, tasks together. Somebody can fall in love with you, marry you and move in.
- **Rise:** citizen, landowner, knight, lord of a village, and in the end your own kingdom, with your own taxes, people
  and walls.

## 11. Things that happen by themselves

Market day, harvest feast, wedding, birth of an heir, travelling circus, plague, fire, drought, a very good harvest, gold
rush, dragon attack, bandit raid, revolt, tournament, war, peace feast. The conditions of the world cause them, not dice
alone. Each one leaves a trace that people talk about later.

## 12. How it stays fast

People are calculated in three ways, depending on how far away they are.

| Distance | What happens | How many |
|---|---|---|
| **Near** (to 45 blocks) | Whole body, all animations, finding ways, talking | up to 40 |
| **In view** (to 110 blocks) | Simple movement, fewer pictures per second, one mesh | up to 60 |
| **Far** | No bodies. Every place is a page of numbers: people, stores, mood, gold | all places |

- A far place is calculated once per game hour, which takes a fraction of a millisecond.
- When you arrive, people are put where they would be at this hour: the baker is in the bakery.
- Traders and armies far away are points that move along the roads. They get bodies when you come near.
- **Budget: 6 ms per frame for everything new.** Today 25 people cost 3 ms. By joining the 6 to 8 parts of each body
  into one mesh, 40 near and 60 in view should fit. That is a goal and is measured in stage 1.
- **Saving:** only what differs from the seed: deaths, births, weddings, stores, relations, reputation.

## 13. How much there will be

| | Number |
|---|---|
| Jobs | 24 |
| Goods | 32 |
| Workplaces and buildings | 18: farm, mill, bakery, brewery, smithy, mine, sawmill, carpenter, weaver, tavern, market, shop, healer, school, barracks, stable, watch tower, toll bridge |
| Feelings | 10 |
| Events | 16 |
| Kinds of bridges | 2, later a sky ferry |
| Lines people say | about 600 to begin with, filled with names and real news |
| People near at once | 40, and 60 more in view |
| People on the measured map | about 14,000, nearly all as numbers |

## 14. The order of work

Every stage ends with something you can play. Size is compared with the town update we just made (= 1).

| # | Stage | What you will see | Size |
|---|---|---|---|
| 1 ✅ | **People** | Villagers in different looks walk, sit, sleep, greet and flee. Speed measured | 1 |
| 2 ✅ | **Daily life** | Homes, jobs, day plan, needs, families, names, feelings, speech bubbles | 1.5 |
| 3 ✅ | **Roads and bridges** | Roads between towns, signposts, rope and stone bridges | 1 |
| 4 ✅ | **Economy** | Farms, workshops, stores, prices, coins, shops with a trade screen | 2 |
| 5 | **Traders** | Caravans and pedlars on the roads, prices that react | 1 |
| 6 | **Guards and bandits** | Patrols, alarm, ambushes, raids, people with health and weapons | 1.5 |
| 7 | **Love and memory** | Friendship, couples, weddings, children, grief, gossip, reputation, crime | 1.5 |
| 8 | **Kings** | Court, taxes, kingdoms with banners, relations, tasks from real needs | 1.5 |
| 9 | **War** | Armies, sieges, captured villages, damage and repair | 2 |
| 10 | **Your rise** | Own house, shop, land, knighthood, your own kingdom | 2 |

Why this order: without people there is no economy, without roads no trade, without trade no bandits, and without all of
it a king has nothing to decide.

**A stage is finished when** it works in the test copy, movement, building and saving still pass their checks, the city stays
within the budget, and you have played it and like it.

## 15. Stage 1 in detail (the next step)

1. Bring the 5 adventurers into the game, in our toon colours and with our ink lines.
2. A builder that mixes heads, hats, capes, bodies and colours, and joins them into one mesh.
3. People in every town, as many as fit the houses, always the same ones for the same map.
4. They walk on streets and through doors, around walls and each other, and stop for the player.
5. First behaviour: stand, talk in pairs, sit at the fountain, sweep, look at stalls, go home at night.
6. First reactions: look at you, wave, step aside, flee from a drawn sword, wolves and dragons.
7. Bandits sit at the fire in their camps. They do not fight yet.
8. Measure: 40 near and 60 in view, target 6 ms.

## 16. Honest limits

- This is by far the largest thing in the game. All ten stages together are about 15 times the town update.
- People talk in written lines, not in free conversation.
- Children, dresses, crowns and aprons need extra pieces or changes to the models we have.
- 100 people with full detail at once do not fit this PC today, therefore the three distances.
- Numbers for balance (prices, harvests, how often bandits attack) need playing and changing.

## 17. Decisions for you

| # | Question | My suggestion |
|---|---|---|
| 1 | Are all camps bandits? There are three camps for every city | Two of three are bandits, the others are resting places for traders and hunters |
| 2 | Can people die for good? | Yes, but children cannot be hurt |
| 3 | How long is a life? | Time only passes while you play. A child grows up in about 20 game days |
| 4 | Can the player be evil: rob, join bandits, conquer? | Yes, with consequences |
| 5 | May houses be destroyed? | Only in raids and wars, and they are built up again |

## Status of the living city (28 December 2026)

- **How the city lives:** fields, forest, mine and herbs lie outside one gate; carts bring the goods to the warehouse; ten
  kinds of shops with their own goods; own working hours, days off and free time; inn, chapel, park, playground.
- **How the city is run:** guards look at who comes in; patrols also outside; training at the barracks; city hall with the
  books of people, money, warehouse, guards and houses; daily taxes and pay; houses can be bought, slept in, let and sold.
- **Still missing:** farm animals in pens, weather, real conversations, harder groups of bandits.

## 18. Sources of the models

- KayKit Character Pack: Adventurers 1.0, CC0, github.com/KayKit-Game-Assets/KayKit-Character-Pack-Adventures-1.0
- KayKit Character Pack: Skeletons 1.0, CC0, github.com/KayKit-Game-Assets/KayKit-Character-Pack-Skeletons-1.0
- Kenney Fantasy Town, Castle and Survival Kits 2.0, CC0, opengameart.org
