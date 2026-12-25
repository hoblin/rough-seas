# rough-seas

Rough Seas: a Vintage Story mod that makes the ocean dangerous and worth going out on. Today the sea is flat, safe and empty, and crossing it means holding W on a raft; this mod gives it storms, surf, predators, boats that break, and things to find below.

No reinvented wheels: what the game already does first, then what Vintage Story's API and asset system offer (JSON assets and patches, behaviours, the mod system), then Harmony patches, then our own code. Anego publishes the source of the API and the vanilla mods (`anegostudios/vsapi`, `vssurvivalmod`, `vsessentialsmod`); read how vanilla does a thing before building beside it. Use vanilla's mechanisms directly where possible; where not, take as little of vanilla as you need, rather than fence off a garden of our own. Vanilla's are worked out over many releases; ours are ours to maintain. To learn how vanilla does a thing, let a subagent find the files, then read them in full yourself and understand the mechanism before applying it; a grep match is a coordinate, not an answer. The engine, `VintagestoryLib.dll`, is closed; `bin/ref` fetches all four into the gitignored `ref/` and decompiles the whole engine into `ref/decompiled/VintagestoryLib/`, one file a class by namespace. Read it there; `dotnet ilspycmd` is for another assembly. Read the current API docs (apidocs.vintagestory.at) and the modding wiki before planning; the game changes between versions.

## Write it like our own game

Treat the mod as a game we own, not a pile of patches. Each system (wind, boat damage, swimming stamina, wrecks…) is its own module behind a clear boundary. A system built this way can later leave as a mod of its own by moving its module, not by rewriting it. Swimming stamina is the first candidate.

Every new text a player sees ships in every locale the game officially supports (the codes in the install's `assets/game/lang/languages.json`), in that language's nautical terms.

The handbook's guide pages (`RoughSeas/assets/roughseas/config/handbook/`) explain the mod to a player, short and in vanilla's style. Both they and the wiki talk to the player as the big tech mods' wikis do (Applied Energistics 2's guide is a good model): plain second person, one step a sentence, saying what to hold, where, and what comes of it, with the reason beside the step. The player does the work, not the rope or the boat; each sentence stands on its own; no literary flourishes, no punchline closing a paragraph, no "she" for a vessel. The wiki (`docs/wiki/`, published by CI on merge; `bin/wiki-links` checks it) holds the depth the guide leaves out. Both always match what the code does: a pull request that changes what a guide or wiki page describes updates that page, screenshots included, in the same pull request. Before changing a wiki or guide page, read it in full, and the other pages on its topic, so the change leaves nothing older beside it that now says otherwise. Before each release both get one more check against what ships, the wiki's roadmap included, to catch what a pull request missed.

A pull request that makes Rough Seas work beside another mod adds or updates that mod's section on the wiki's page of tested mods (`docs/wiki/Other-Mods.md`), not a page of its own, in the same pull request. The section gives the mod's tested version and verdict, and says how the two play together in one mod set: what the other mod does beside ours, what we changed in how it behaves, and what someone building a server or another mod should know. It is written for server owners and modders, and it doesn't cover our own bugs fixed on the way. Otherwise this knowledge lives only in a closed pull request.

## Classes and their interfaces

Each class answers for one thing, and what it knows stays inside it, behind a small public interface. SOLID holds for a small mod as much as for a web backend, and it is what keeps later changes cheap.

A class asks another for what it needs through an interface made for that question, never by reaching into the other's internals. When one class starts knowing another's insides, its logic sits in the wrong place: move it to the class that owns it.

A kind of thing is a type. Its variants are subclasses, with what they share written once in their base, not flags that another class checks. What is general is written apart from the particular things it acts on, so that it can leave as a library of its own; each particular thing brings only its data and what makes it different.

## Physics decides

Every mechanic is derived from physics; that is why the game feels real. Model what physically happens, feed the model measured quantities with their sources, and let the outcome be whatever it gives. Never choose the outcome first and tune a number to reach it.

Randomness is part of the physics too: the real spread of the world the model describes, never a die rolled for variety.

When the game feels wrong, find the wrong input or the missing mechanism. Where nothing was measured for the thing itself, take the closest real analogue that was, and name it beside the number; never stand in an unrealistic model for missing data.

## Tools first

When a task has no tool that fits, stop and build one: a little time spent now makes this task and every one after it simpler and faster. Keep it in proportion, though. We are building a mod, not a mod-building toolkit, so build the tool a task in front of you needs, not one for a task you imagine.

> A man comes across a woodcutter who has been sawing at a tree for hours and getting nowhere. "Your saw is blunt. Why don't you stop and sharpen it?" "No time. I've got sawing to do."

## Toolchain

All of it is scoped to this repository. [CONTRIBUTING.md](CONTRIBUTING.md) covers setup, building and testing.

- **The test bench.** `bin/client` and `bin/server` start the game with the mod; each clone of the repository runs its own, side by side. `bin/game` drives the running client from the shell, through the dev-only `AgentBridge` mod: it can run commands, read state, aim, press keys, follow handbook links and take screenshots, with no window focus. **`bin/game help` explains all of it**; read it before you first test in the game.
- `RoughSeas/` is the mod; `./build.sh` packages a release into `Releases/`.
- **Modeling.** `bin/model` edits, previews and checks shape JSON in Blender, headless; **`bin/model help`** explains it.
- `mise.toml` pins the .NET SDK, Node and Blender, and sets the bench's environment: the install of the current game (`GAME`), and this clone's name, data folder and ports. A clone's own values (another install path, ports, a desktop workspace) go in its gitignored `mise.local.toml`. mise puts all of it on PATH and in the environment here; in a shell that doesn't load mise, run tools through `mise exec --`.
- `ilspycmd` is a local .NET tool (`dotnet-tools.json`): `dotnet ilspycmd <assembly>`.
- **Profiling.** `bin/profile` traces this clone's game and reports where our code spends its time and what it allocates; **`bin/profile help`** explains it.
- **Game versions.** `bin/compat` says whether the mod works on a game version, with no game running; **`bin/compat help`** explains it.

## The oldest game we support

We always design and build against the latest game version, `GAME` in `mise.toml`. The oldest supported version is `dependencies.game` in `RoughSeas/modinfo.json`, and the only check against it is `bin/compat` in CI. When that check fails, the pull request raises the floor, in `modinfo.json`, to the lowest version where everything passes (`bin/compat walk`), without asking, and never changes our logic to fit an older version.

Code that depends on how a vanilla method behaves, not just on it existing, says so next to itself with `[ReliesOn]`. When vanilla's method differs in a checked version, `bin/compat` lists its C# diff beside that sentence. Read it: if what we rely on still holds, record it in `GameCompat/read-changes.txt`; if not, raise the floor. A record stands until `GAME` moves. `[ReliesOn]` names the method that holds the behaviour, since only that method's own body is compared. Code that matches text in a vanilla asset, a shader anchor for one, declares it with `[ReliesOnText]`.

## References

**The design.** `docs/design.md` is the project's architecture, and new work conforms to it. Read it in full before any work in this repository.

Only a maintainer changes it. An agent edits it only after a maintainer has explicitly approved that specific change, whatever its size, including a typo or a link. When work shows the design wrong or incomplete, say so to the maintainers. Don't edit it yourself. A pull request from anyone else that touches it fails CI.

Each holds what one kind of work needs; read it in full before that work. They are the rakes stepped on already.

- `docs/modding.md`: before writing mod code (patches, entities, behaviours, physics).
- `docs/vanilla-at-sea.md`: before working on boats, anchors, ropes, accessories or lightning.
- `docs/sea-and-weather.md`: before working on wind, rain, waves, storms, currents or the sea map.
- `docs/bench.md`: before testing in the game, with `bin/game help`.
- `docs/modeling.md`: before changing a shape, with `bin/model help`.
- `docs/qa.md`: before a release's QA session, with `bin/qa help`.
- `docs/wiki-pictures.md`: before taking or retaking a picture for the wiki, the handbook or the mod page.

## Think about what you are asked

A task is written before its author has seen what you see. When what you find makes a step pointless or wrong, say so and ask before doing it; never carry it out to the letter. Development without good communication is poor development.

## Tickets

Tickets are GitHub issues in this repository. Scope is the ticket's own work, not size. In scope is what the ticket's own work needs: a fault in what the ticket builds or changes, or one your own change brought in; the test is that without the fix the ticket's "Done" isn't met or its change is wrong. That is fixed in the same pull request, whatever its size. The ticket's own symptom met again elsewhere (another jump when the ticket is a jump) is in scope too: the symptom is the scope, every instance of it. Everything else is out of scope, however small: a fault in a vessel, mechanic or text the ticket doesn't name, even one with the same cause, even a one-line fix. List it in your report as a follow-up; once the ticket's work is done, before merge, the maintainers decide each one: this pull request or an issue of its own, labelled `agent-filed`. When in doubt, it is out of scope until they say otherwise. Tickets the maintainers settled carry `decided`. The two are not equal: a finding from a review subagent sees a slice of the code and imagines what could go wrong; it is filed so it is not lost, and it is read with suspicion before anyone works on it. State the evidence in such an issue (what you saw, where) rather than the fear.

A `decided` ticket is ready for anyone, an outside contributor included: say on the issue that you take it. The rest wait for the maintainers: `agent-filed` until they confirm it, `draft` and `parked` until they settle.

An outside contributor proposing a wholly new feature, one that's neither in the design nor in a ticket, should consider opening an issue first and starting once a maintainer labels it `decided`. Work started without one may be closed if it goes against the mod's direction.

One ticket ships as one pull request. A big PR is fine here, since our reviewers review it. When a ticket turns out to hold too much, the extra part becomes its own ticket, agreed with the maintainers; it doesn't become a second PR.

## Done means played

A player meets your work at sea, not in the diff. Before the PR leaves draft, load the mod into the game and see the change happen: the storm rises, the raft breaks, the shark comes. A test that passes is not a mechanic that plays well.

Verify it yourself, through the bench. Never hand an in-game check to a human; ask them for decisions only. When the bench can't drive a check, build the tool. Debug from the log, not the screen: every decision our code makes logs a debug line (`grep -a '\[climate\]\|\[seas\]\|\[storms\]\|\[vessels\]\|\[shipyard\]\|\[sounds\]\|\[shore\]\|\[person\]\|\[ew\]\|\[we\]\|\[shipwright\]\|\[pml\]\|\[cargo\]\|\[wind\]\|\[sail\]' "$BENCH_DATA/Logs/server-debug.log"`; what a client decides, such as the sounds it plays itself or the piles a hold draws, is in `client-debug.log`).

Close the game when you're done testing. A bench client left running holds the machine's video memory, and three clones' games starve everything else. `bin/client stop` saves the world, waits for the save and stops the client; killing its tmux session instead loses whatever changed since the last autosave. A server stops with `/stop` in its tmux session, `$BENCH-server`.

## Shipping

The maintainers' pull requests are reviewed by our own reviewers: in the `/rpi:feature` flow's review step, run `/rpi:review-pr self-review <number>` with the reviewers and the loop below. Tell the skill which reviewers to run, and give each `rpi:review-generic` only its own domain and focus, so no reviewer reads another's brief. A pull request over 1000 lines of diff gets the full team below; a smaller one gets a single `rpi:review-generic` over the whole change: whether it delivers the ticket, fits the architecture, and, where it changes physics, gets the physics right. An automated reviewer's finding is advice, not a gate. Judge each one on its merits: fix a real defect or a real risk, and decline a nitpick, a style point or a speculative edge case with one line in your report saying why the code stays. A small finding worth doing is fixed in the same push, not left for an issue.

The full team, each run blind, on the diff, the ticket and the history only:
- `rpi:review-ticket-delivery`, `rpi:review-docs`, `rpi:review-performance`;
- `rpi:review-generic` on **the xUnit tests**, since the standard test reviewers are for RSpec and minitest;
- `rpi:review-generic` on **the mod's architecture**: does the change fit `docs/design.md` and this file's principles (modules behind clear boundaries, one class one job, kinds as types, vanilla before our own code);
- `rpi:review-generic` on **physics**, when the pull request changes a mechanic's physics: is each physical law right as coded, does each number carry a measured source, is no outcome tuned.

The loop:
1. Open the PR as a draft and run the self-review. Stop before the skill's Self-Review Finalization: the PR stays a draft until the loop ends.
2. Fix what you accept, push.
3. Run the skill again with only the reviewers whose majors you fixed: a fresh blind pass, not a check of your fixes, so they can find what they missed.
4. Repeat until a pass leaves no major you accept. Then `gh pr ready <number>`, wait for CI, and squash with the PR's title and body. The ruleset lets us past the code owner's approval only with `--admin`: `gh pr merge <number> --admin --squash --subject "<title> (#<number>)" --body-file <body file>`.

The maintainers' agents merge their own pull requests; an outside contributor's waits for the code owner's review.

A PR that conflicts with main gets no CI run. Before every wait for CI, ask `gh pr view <number> --json mergeable --jq .mergeable`: `MERGEABLE`, `CONFLICTING`, or `UNKNOWN` (ask again in a few seconds). On `CONFLICTING`, merge main in (a merge commit, never a rebase or force-push), push, and only then wait.
