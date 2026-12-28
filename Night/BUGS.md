# Bugs found in the night

"Fixed, not played" means: changed in the code, read again, and checked for typing mistakes. Unity has not opened it yet.

What | Where | How to see it | How bad | State
---|---|---|---|---
Planks run out: 0 to 6 made in a day, 31 wanted. The saw outside the wall stands beside the depot, but the sawyer fetched each trunk from the warehouse inside, about 130 steps away | cities and towns with farms outside | `CityTest`, line "made" | middle | fixed, not played
One swing hits a whole group | raids, camps, roads | `PlayTest` | middle | fixed, not played: two, or three with the full turn
A thief who fell in a fight could be arrested on the ground, and then stood up again | towns | steal, then a raid | middle | fixed, not played
A hunting pack waited for a wolf that was dead or far away | wild land | watch wolves hunt | small | fixed, not played
A wedding that was broken off left its guests for the next one, and one vow was missing | towns | rare | small | fixed, not played
Whoever ran from danger on the way to eat used up food at home | towns | not easy to see | small | fixed, not played
Road bandits hurt a trader who was already out of reach | roads | `CartTest` | small | fixed, not played
Fighters made a little garbage in memory with every step | all fights | profiler | small | fixed, not played
Few people reach a seat at noon | towns, 12 to 14 o'clock | `CityTest` | small | tried: they walk faster to the kitchen. Not known if it is enough: a city has only about 20 seats
Large dark violet areas on the ground | test pictures | `CityTest`, `HallTest` | middle | open, needs a picture
Road bandits fight in a simpler way than those in camps | roads | `CartTest` | small | open
Goods from outside are counted twice in the test line "made" (once at the depot, once when the cart brings them) | only in tests | `CityTest` | small | open. Planks must be judged with this in mind
