# Garden

> How the Garden app works today. Read it before changing the tree, the crew, the 3D view or what others see of a shared tree.

Garden is one bonsai tree that a crew of AI agents keeps in shape while it grows. Each person has their own
tree and crew, in their own app instance. A person can cut branches, share a copy of the tree by a link or
in a gallery that everyone sees, and grow a copy of someone else's tree.

## The tree

`Bonsai` is the whole simulation. The tree grows a day at a time. Wood and leaves have weight, more when it
rains: a branch sags and can snap, and a trunk with a lopsided crown is pulled over until it falls. The same
start and the same actions always give the same tree. The shape score, 0 to 100, says how well the tree
fills the dome over the pot. `Survey` describes the tree in words, with a list of what each kind of work
needs, and is what the agents read.

## The crew

The crew is a `Crew` of agents. Kenji cuts and pinches, Aiko wires and bends, Hana waters, and Sensei judges the
tree now and then and tells the first two what to do. Each agent has only the tools of its own work, from
the classes in `Capabilities.cs`. The shears refuse a cut that is too large or would leave the tree too bare.

`TickAsync` grows the tree by one day a second, or three. It wakes an agent only when there is work for it, and it
holds the day while an agent is saving a branch or a trunk. AI calls cost money, so the tree grows only
while someone is watching, stops after a long run, and the crew has a limit for each day (below).

A person can add their own agent, such as Claude Code, through the MCP address under "Invite your own
agent". It joins the crew as the Visitor, with every tool.

## Saving and sharing

`GardenApp.Gallery.cs` keeps each person's tree in `own_trees` and the shared ones in `shared_trees`. A
shared tree is a copy with an address of its own (`/tree/<id>`), so growing the original does not change
it. Whoever has the address can open the copy and grow one from it. The maker's page of the tree has the
link, a switch that shows the tree in the public gallery, and a button that deletes it. The switch starts
off, in the share dialog too. A replaced tree can be brought back until the app restarts.

The gallery lists a person's own shared trees first, whatever their age, and then the newest 60 that their
makers show to everybody (`Sharing.Gallery`).

## What others see, and what is checked

| What | Where it comes from | When it is refused or can't be checked |
|---|---|---|
| The tree's name and "Made by" | Typed by the maker, cleaned to one line of 40 characters (`Sharing.Clean`). `Sharing.WhyNot` refuses addresses, links and long numbers. Then OpenAI's moderation model reads each, and a language model (Gemini 3.8 Flash) judges both, because a moderation model says too little of a bare name. It refuses a first name with a surname too | Nothing is shared, and the maker is told. Nothing is shared either when a check could not run |
| The picture in the gallery | Drawn by the server from the saved copy (`Bonsai.Portrait`), 512 pixels square. A browser sends no picture | A tree that can't be loaded has no picture |
| The tree in 3D | Drawn in each browser from the segments of the saved copy | |

The names are checked on every share. A tree that was shared before the checks has `checked = false`: others
see it as "A bonsai" by "A gardener" (`Sharing.Card`), it is in nobody else's gallery, and its names are
checked when its maker switches the gallery on. "Made by" starts as "A gardener", never as the name of the
account. The crew is told only how the tree stands, and none of a person's words.

The columns `picture` and `picture_type` held pictures that browsers sent. Nothing reads them, and they stay
only until the version that wrote them is no longer deployed.

## What is stored, and when it is deleted

- `own_trees`: the tree in a person's pot. `shared_trees`: the copies they shared, with the two names.
  `garden_used`: how many turns of the crew and how many shares the person used today.
- **Delete my data**, under "About Garden" in the menu of the first page, deletes the person's rows in
  `own_trees` and `shared_trees`, for guests too. The links stop working, also on pages that have the tree
  open (`SomebodyForgotten` tells the other instances). The pot gets a young tree, which is saved only when
  the person does something with it, and a share that was being checked is not written (`Keeping`). A copy
  that somebody else grew is theirs and stays. The count of what the person used today stays, because deleting it
  would let them start the day's limit again.
- Deleting an account deletes the rows of all three tables (`[PersonalData]`, and `EraseUserDataAsync`
  with the same statement as the button). The person's instance, if it still runs, saves nothing again.
- `CleanUpAsync` runs daily and deletes a tree in a pot that its person has not opened for 90 days, a
  shared tree that nobody has opened or copied for 90 days, and the counts from before yesterday.
- The log has user ids, and no names and no address of a shared tree.

The crew runs on Claude Haiku 4.5, the checks on OpenAI's moderation model and Gemini 3.8 Flash. None of
them trains on what it gets (`dataPolicy` in `data/ai/ai_models.json`). "About Garden" says this.

## Cost and limits

`Allowance` holds for each person and UTC day, and `WhyNotUseAsync` counts and checks in one statement:

| What | Limit | After that |
|---|---|---|
| Turns of the crew: an agent is woken, or the master is asked | 400 | The crew rests until tomorrow. The tree still grows and the person can cut it |
| Shares, and names checked for the gallery | 10 | No more sharing until tomorrow |

The visitor is the person's own agent and costs the app nothing, so it is not counted. A turn costs about
0.008 credits by estimate from the app's bills, so somebody who uses the whole day costs about 3 credits.
A turn that could not be counted is not taken.

## The 3D view

`frontend-node/src/lib/bonsai` draws the tree with three.js from the segments the server sends, and makes
the sounds. `BonsaiView.cs` is its server side.

## Rules for changes

- A list in `Survey` names only what its agent's tools accept. An agent that is told to make a cut the
  shears refuse does nothing, and the trunk falls.
- `SeasonTests` plays a scripted crew for 240 days and fails when a trunk falls or the score is low. After
  changing a prompt, watch the real crew for at least 150 days too.
