# Report of the night

## 1. In short

- **The game was not played this night. No test has run.** The plan is not finished.
- Two things were in the way. The first two runs stopped because the Unity secrets were missing. After that, Claude was not allowed to push to GitHub, so no new run could start.
- Eight small bugs are repaired in the code, and one more change is a try. Unity has not checked them.
- **Do not take this over into the game yet.** First a run must pass.
- `main` was not touched.

## 2. Fixed bugs (not played yet)

- **Planks:** the sawyer outside the wall walked far into the city for each trunk. Now they take it from the depot beside the saw.
- **Groups of bandits:** one swing hit everybody. Now it hits the nearest two, and the full turn hits three.
- **Thieves:** a thief who lay wounded could be arrested and then stood up. Not any more.
- **Wolves:** a pack no longer waits for a wolf that is dead or gone.
- **Weddings:** a wedding that was broken off no longer disturbs the next one.
- **Running away:** people who run from danger no longer use up food at home.
- **Road bandits:** they no longer hurt a trader who is out of reach.
- **Memory:** people who fight make less garbage.

## 3. New and better

Nothing new. Only one try: hungry people walk faster to the kitchen at noon.

## 4. Not finished or not sure

- Not one of the tests ran: `CompileOnly`, `Course`, `PlayTest`, `HallTest`, `CityTest`, `LawTest`, `CoinTest`, `EndlessSave`.
- The new way to switch on the Unity licence has never been tried.
- It is still not known if Unity can draw on the GitHub computer.
- The code was only checked with another tool that knows an older Unity and not all packages. It found no new mistakes. That is much less than a real test.
- Fights with groups are harder now. Nobody has felt yet if it is too hard.
- Only a part of the code was read: people, towns, law, city hall, road traders, and parts of the fighting and the animals.
- The dark violet ground is not explained. It needs a picture.
- Animation, monsters, new tasks and nicer towns were not started.
- There are no pictures.

## 5. To try yourself (after a run has passed)

1. Fight a bandit camp: one swing should hit two, not all.
2. Stand at the saw outside a city: the sawyer should go to the depot and back.
3. Read "Warehouse" in the city hall in the morning and in the evening: planks should grow.
4. Look at the tables at noon: do people sit and eat?
5. Load an old save: town, coins and houses should be as before.

## 6. Decisions for you

1. Can you give Claude the right to write to this repository on GitHub?
2. Are the two Unity secrets (UNITY_EMAIL and UNITY_PASSWORD) in the repository now?
3. Is a swing that hits two or three right for you?
