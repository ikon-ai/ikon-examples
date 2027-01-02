<!-- IKON tool commands rewrite this file and keep only the edits below the ikon-user-content-below marker. -->

# IKON app development guidelines

## Quick start

1. New app or feature: `ikon docs _start --section "Words in the request" --all` (exact name) and `--search "<words>"`, one topic at a time. New app: your kind of app's part and `ikon docs product-design --section "First build checklist"`. With data: list the tables, whose rows each holds and each row's states (`declared-data-model`). Write it, `ikon run --ai mock --messages capture --schedules manual --detach` (`--yes` once deployed), then `ikon browse --steps "observe"`.
   Before writing a call: `ikon docs <Type>`, or `grep -B1` a member in `docs/Ikon.Agentic.Docs/api/` (notes are the line above).
2. Pick the language (not English: `ikon new --lang` or `ikon language set`, then `frontend-fundamentals` "Internationalization (i18n)") and who shares an instance (`app-structure`, `ikon new --share`): `SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId)` is one per user, `SessionIdentity()` one for everyone, `SessionIdentity(string? Room)` one per `?room=`. Signed-out visitors: `ikon new --guests`, or `[[Surface]]` with a `Name`, then `[Surface.Auth] Guests`: `"off"` (default), `"shared-user"` or `"per-visitor"`.
   Private app (`ikon new --private`): `Roles` admit only people given a role (creator: `admin`); a public site with staff: `public-site-staff-area`; else nobody is `admin` until `ikon profile role add admin --me` or `first-user-becomes-admin`.
   Admit listed people by `ctx.Email?.Address` once (null for a guest; a domain: `IsAt`), then by user id (`roster-email-match`).
3. Instances share only databases, files, `Global*` values and `[Cell]`s (fast writes); `[Scheduled]` methods, MCP tools and endpoints (`[HttpGet("/x")]` serves `/api/x`) run in the empty-identity one unless a minted URL or a user bearer token (`[Mcp]` default; needs a user id field) picks another. Records go in a database; when a row changes, a revision cell redraws every open screen (`database-list-live-refresh`).
   Any client, guests too, reads every `[App]` reactive, private fields too, and a reload is a new client with fresh `ClientReactive`s: personal data and what a reload must keep go in `User*` reactives or a database. A role check in the render hides nothing: a shared value only some may see needs `[RequireRole("admin")]` or `[ServerOnly]` on the field. More: `reactive-state` "In short".
4. A local run uses the app's cloud data, and a deploy serves those rows, mock answers too (`app.Schedule` stays local); deleting test data: `databases`. Required rows go in `OnStarting`.
5. Database commands act on the linked app unless given `--target`. An outside program: its language's SDK guide.
   `--ai mock` calls only forced tools; `--ai-script <file>` scripts them (`ai-models`).
6. Before calling it done, check the diff against "How an app is built": no render or control handler writes the database; every write to a content table goes through its write path, except erasure and "delete my data", which write directly; each table with a person's id is declared, cleared on erasure (changes-table copies too) or kept with a comment on why; `ikon browse --as-agent` refuses each person-only control; no IKON078/079.

## Architecture

A deployed instance has 1 CPU and 256 MB by default (`scaling`); the image has .NET and `ffmpeg`, no Python or extra fonts. Data stays in its region (`regions`); many models are global-only (`region-pinned-ai`).

**UI** is C#: `view` method calls in `UI.Root([Page.Default], content: view => { ... })`. `frontend-node` is that UI's shell: write React only in custom nodes (3D, WebGL, canvas games, offline parts) and never `fetch` the app's endpoints.

**Styling:** Crosswind (Tailwind v4 classes) in one C# string array. Use semantic theme classes (`styling-and-motion`). A missing colour is a theme role (`new IkonTheme { ["primary"] = "amber-400" }`, `theming`); a raw hex (`bg-[#…]`) is IKON013, except a colour from the data: `$"bg-[{item.Hex}]"`.

## Running and checking the app

Test locally, not deployed. `ikon run --format text` blocks.
Builds take minutes: no short timeouts or `| tail`. Use `--detach` on `run`, `build`,
`link`, `bundle` and `deploy`, then `ikon status --wait --timeout 80` (max 100; exit 3 = wait again, in a new shell call). After a run starts, only
`ikon build` type-checks edits (`npx tsc --noEmit` in `frontend-node`: TypeScript alone). `build/app/artifacts/bin/<App>/debug/ikon-server-info.json`
has the URLs: share the local one after UI changes. `ikon stop` saves persistent state. A `.cs` edit under `app/<App>/` hot-reloads
the run (a compile error keeps the old build, a throwing `OnStarting` none, an edit that cannot apply live (a `Main` edit outside lambdas) restarts (start-built reactives keep values; fields, caches, rooms reset); `browse` prints the error;
`ikon status --wait` waits for it, exit 1 if failed; wait after the last save); a `.csproj`,
`ikon-config*.toml` or `OnStarting` change needs `ikon stop` and a new run, and a `schema/*.tp` change `ikon schema` or a new run. Check the app as text (`--text-only` needs no browser):

```bash
ikon browse --text-only --steps "observe"  # text + [id] handles
ikon browse --steps "fill Message hello; tap Send; wait-absent 60s Thinking; wait 5s --new Sent"
ikon browse --steps 'tap Host; capture code /Room (\w+)/; as bob: fill Room code ${code}; tap Join'
```

`browse --help` lists steps. Acting steps print only what changed. `observe`,
`tap`, `fill`, `upload`, `expect` and `wait` take the names and text in custom React components too; a canvas needs a `content` text prop. `wait 15s Sent` returns once the text shows, or if it showed before
the last tap, once the tap's handlers return. `--new` waits for new text. A bare `wait 15s` ends at the
app's first update or when those handlers return; only `sleep 15s` pauses. Each run is a new
client that ends with the run, as does what the app keeps only while a client is connected: a script names controls by label
and plays the flow in one run. PowerShell strips quotes: use
`--steps-file scratch/steps.txt`. `hold`, `mic` and `--fake-media-file` test a voice or camera app.
`look`, `upload`, `mic`, `audio` and custom nodes need the page (no `--text-only`).

A script worth keeping is a **check gate**, `.ikon/gates/<name>.toml`: `ikon test` runs it on
the local run or the deployed app, and `deploy --require-gates` needs all to pass locally.

`--app-id <space>` or `--target <name>` makes `browse` and `test` drive the **deployed** app;
without them, the local run, else the linked deployed app, read-only: steps that act need `--app-id`. The page signs in as you when
the app offers the method you used for `ikon login` (or email, for an organisation app); `--as-guest` is a new guest each run, `--guest-name <name>` the same one; on a
local run `--as-user <name>` acts as a named test user (`--role`), and `as <name>(<org role>)+<role>:` as another up to the
next `as` (`as me:` is the run's own). Deployed, `as <name>:` is a pageless guest (none on a private app: use a local run); a room it hosts ends with it. Guests
of a surface with `Guests = "shared-user"` are one shared user, and `browse` opens no page there: use `--text-only`, or a local run for `look`.

`ikon run` takes `--ai real|mock`, `--ai-script <file>`, `--messages send|capture`
(overridden by `--email`, `--sms`, `--whatsapp`) and `--schedules auto|manual`.

## The IKON tool's commands

`ikon help search <words>` finds a command, `ikon help <verb>` explains it, `ikon help` lists all: source
(`save`, `pull`), ship (`deploy`), services (`db`, `secret`, `email`), operate (`logs`, `costs`), account. `ikon ai` calls AI models.
JSON from browse, test and login is one object per line.
Save with `ikon save`: it moves binaries to the Asset store and merges others' saves. Git reaches the app's repository only at `ikon://<id>`.
`ikon pull` gets theirs. `ikon deploy` saves first once there is a commit, unless `--no-save`.
Inside a larger repository, use its own git. Link to another app: `ikon link --app-id <id>`.
On failure, stderr ends with `{code,message,next}` after notices. Settings: `ikon-config*.toml`,
each commented; `ikon-config.<name>.toml` for `--target <name>`.
Use file tools. PowerShell 5.1's `cat`/`Set-Content` garble non-ASCII.
IKON bugs: `ikon report create`.

Root folders (`app-structure`): `app/`, `frontend-node/`, `frontend-flutter/`, `private/`,
`public/`, `branding/` (replace `logo.png`, then `ikon icon`), `emails/`, `legal/`, `router/`, `schema/`, `tools/<runtime>/` (programs the
app runs; source in `tools/source/`), `container/`, `devices/` (programs on other
machines), `scripts/`, `scratch/` (git-ignored,
not `/tmp`), `reference/`, `test/`, `release-notes/`, `.ikon/gates/`, generated
`build/` and `docs/`.

## How an app is built

- **One action, one method.** Each change to the app's data (a row, a file, a `[Cell]`) is one method that checks whether it may run, writes and returns what it did. A `WhyNot<Action>` beside it (if it has a rule) returns the reason or null, which the button shows and the action refuses with (`UserException`). The button, the app's AI, agents and MCP tools all call it; a handler never writes data itself (IKON078; `one-core-three-readers`).
- **A small model.** One table per kind of thing, not per feature; store nothing computable; a feature is a query. A person's own rows: `[PersonalData("table", "column")]` on the app class; a team's rows: clear the id in a `[Trigger(TriggerEventType.UserErased)]` method taking `UserDataErasureEventArgs` (`declared-data-model`; IKON079 checks only `user_id`/`owner_id`/`owner_user_id`).
- **Undo puts back recorded rows.** One write path per content table (tasks, comments; not settings, roles, membership) records each row before and after; Undo writes "before" back, not a hand-written inverse; an empty change has no Undo (`undo-from-recorded-changes`).
- **Agents use the app too.** `[AgentUI]` beside `[App]` lets outside agents use the pages as their person. Put what only a person may do in `view.OnlyHumansCan(content: …, what: "pay")` and start its action with `OnlyHumansAct.Require("pay")`; that check blocks only presses on a page, so the app's AI may only propose the action, through an object whose method is `[Function(Effect = FunctionEffect.PersonApproves)]`, passed to `Tool.From(…)`. Hide a section from agents with `view.OnlyHumansSee`, text with `UIViewNode.PrivateProp`.
- **Retries and restarts.** Long or costly work records its state first and resumes (`durable-agent-run`). First save a payment change as a row; check it on retry (`payments`); a message that must arrive is an outbox row with a unique key, sent at least once by a `[Scheduled]` method (`outbound-webhooks`).

## What the app must contain

Build only what the KIND of product's ordinary workflow needs.
Every control works or is disabled with its reason in `disabledReason:` (a tooltip) and as text beside it; changes to content, AI-made too, can be undone; a filter never loses records; anything reaching outside the app (`app.Payments`/`Email`/`Telephony`/`Notifications`, a publish), changing roles or deleting what Undo cannot bring back needs a person to use a control or setting naming it, never an AI turn.

## How the app must look

First set a visual direction with `new IkonTheme { … }`, `["primary"]` included (IKON015; `Mode = ThemeMode.Fixed` for a single look), and write it to `branding/brand.md` (`product-design`).
**Build warnings:** `view.Card` pads itself: no `p-*` on it or its only child (IKON026), but a Column styled as a card without `view.Card` needs `p-5` (IKON034); empty lists: `view.EmptyState` (IKON038); tabs: `view.Tabs`, `listStyle: [Tabs.NavList], triggerStyle: [Tabs.NavTriggerMd]` (IKON039), not buttons (IKON041), max 4 (IKON052), else `view.NavBar` (max 5).
One primary action per screen; `Card.Elevated` for what matters and one flat colour per card (IKON011); padding in a max-width `Layout.Page` (a Column, never a Row; header rows: `Layout.PageWidth`);
loading and error states; buttons beside a title in `Layout.Row.Actions`; a phone is the default client: an `h-screen` Column as root, a `ScrollArea` in a `flex-1 min-h-0` parent, rows that wrap or stack below `md:`, checked at phone width first; pages: one `view.NavOutlet` per screen, switch on `app.Navigation.CurrentPath`, `path:` on the opening control (`app-structure`); tab titles: `accessibility`.

## Common Pitfalls

`pitfalls`: each rule in full.

- **State**: reactives are fields built with their initial value, `private readonly ClientReactive<int> _count = new(0);`, no `app` argument (CS1503). Lists are `[Client]ReactiveList<T>`/`ReactiveDictionary`/`ReactiveHashSet` (IKON002), changed on the reactive (`_todos.Add(x)`; `.Value.Add` is CS1061). A render reruns only for a reactive it read, not a plain field (join-time state: a `ClientReactive`); there is no `view.Dynamic`/`Watch`/`Bind`/`Keyed` (CS1061). A render only reads (IKON031/059), cannot `await` (CS4034): load in a handler.
  Outside a handler, name the client: `_x.SetFor(ctx.ClientSessionId, v)` (an `int`). A field a `TextField`/`Select` binds to is a `ClientReactive`: a `Reactive<T>` is shared by the instance's browsers (IKON018/019).
- **Emerge** is static: `await Emerge.Run<T>(LLMModel.Claude55Sonnet, pass => { pass.Command = prompt; })`. AI calls throw: catch, show a retry. A control handler that throws shows nothing: the scaffold subscribes `UI.ActionFailedAsync` in `Main`; keep it.
- **View calls**: the leading style array is positional (`CopyField`: `value` first), `"default"` first or the theme goes (IKON025: `["default", "gap-3"]`), the rest named (CS1744, CS8323, IKON003). Display text is `text:` (`Markdown`: `content:`); Dialog, Alert, EmptyState: `title:`/`description:`. Form controls take `bind:` or `value:` + `onValueChange: async v => …` (a lone `value:` is read-only, IKON027). Only `Box`, `Button`, `Card`, `Image`, `Link`, `NavItem`, `TableRow`, `ToolbarButton` and charts take `onClick:`.
  A button's style is one token, `[Button.PrimaryMd]` (deleting: `[Button.OutlineErrorSm]`, IKON044); no `variant:`/`size:`.
- **Databases** (Dapper): a `snake_case` column needs an alias (`client_id AS ClientId`); a list filter is `= ANY(@ids)` (`IN @ids`: error 42601); `bigserial`/`bigint`/`count(*)` read as `long`; `EXTRACT`, `avg` of an integer, `sum` of a `bigint` as `decimal` (cast for `double`); `timestamptz` as `DateTime` (UTC, not `DateTimeOffset`); `date` as `DateOnly`, `time` as `TimeOnly`.
- **Logging**: `Log.Instance.Info/Warning/Error($"…")`, not `app.Logger` (CS1061).
- **Email**: a newsletter is one `SendBroadcastAsync`, not a `SendAsync` loop (`email`).
- **Inputs**: `TextField`/`TextArea`, not `Input`; `Select(label: "x", options: [new SelectOption(v, l)])`; `FileUpload(maxFileSize:)` needs `onValidationError:` (IKON089).
- **Colours**: `{bg,ring,outline}-primary` = page, `border-primary` = neutral; brand: `{ring,border}-brand`, `bg-brand-solid`, `text-brand-secondary`.
- **Structure**: keep the `[App]` class, its two records, the top-level `return await App.Run(args);` (CS5001) and the global namespace (CS0234/CS8956). Other .cs files hold `public partial class <App>` (CS0106/CS8803); extension methods, a growing app's rule classes (`app-structure`) and a record a top-level type uses are top-level (CS0246).

## API Reference Guides

Each agent guide is `docs/Ikon.Agentic.Docs/guides/<name>.md`, one subject per guide:

- **accessibility**: names, headings, landmarks and focus for screen readers
- **agent-stages-and-history**: stage machines, pass records, journals and checkpoints
- **agent-threads**: long-running agent threads, sub-agents, artifacts, budgets, asking the user
- **ai-advanced**: text-to-SQL, AI database and storage
- **ai-data-handling**: where an app's AI calls run and what is kept of them
- **ai-image**: image generation, upscaling, depth maps, segmentation and 3D meshes
- **ai-library**: providers and failures, timeouts, model lifecycle, custom models
- **ai-models**: choosing an LLM model; LLMContext
- **ai-speech-and-audio**: text to speech, speech recognition, sound effects and music
- **ai-video**: video generation and enhancement; Video Playback
- **ai-web-and-data**: web search and scraping, classification, decisions, OCR, embeddings, retrieval
- **app-api-reference**: IApp and host service signatures
- **app-container**: the cloud server image; bringing programs, fonts and packages
- **app-files**: the app's public/ and private/ files, binaries kept out of git, file URLs
- **app-structure**: the app class, identity, lifecycle, files, legal pages, navigation, client functions, join-URL QR
- **asset-system**: cloud files and JSON, metadata, expiry, concurrency
- **audio-video**: playing and capturing audio and video, effects, calls, broadcasts, synthesis
- **authorized-apps**: acting for an organisation's members
- **autopilot**: the app's Autopilot record: issues, suggestions
- **browser-connector**: a Playwright browser an agent or the app's code drives
- **charts**: charts and sparklines
- **ci-authentication**: authenticating the IKON tool on a build server
- **component-vocabulary**: the enums, records and event arguments components take
- **compute**: safe agent code
- **connect**: connecting a computer to IKON Studio and apps
- **connected-repositories**: app code on GitHub or another git host
- **connections**: programs calling the app with a key
- **connectors**: Google, Microsoft, Slack, GitHub, HubSpot, IMAP mail, a browser
- **consent**: asking for and recording end-user consent
- **conversations**: channels, threads, direct messages and AI agent members
- **costs**: the app's AI costs in credits, per day and per usage event
- **crosswind-reference**: recipes: style arrays, variants, motion, layouts
- **csharp-primer**: modern C# idioms and the syntax mistakes that fail a build
- **custom-map-component**: an interactive Leaflet map as a custom component
- **databases**: Postgres, SQL with Dapper, EF Core, pgvector, migrations and seed data
- **dev-channel**: using a platform or tool fix before it is released
- **device-capture**: phone sensors, offline recordings, lock-screen activities, background uploads
- **email**: sending and receiving email
- **emergence**: Emerge.Run<T>: structured output, tools, chat history, cancellation
- **endpoints-webhooks**: HTTP endpoints, HTML pages, webhooks, MCP tools, sockets and scheduled methods
- **firewall**: the hosts and ports a network must allow for IKON apps
- **frontend-fundamentals**: custom React nodes, sign-in, embedding, branding
- **function-registry**: functions clients and other programs can call
- **getting-started**: installing IKON and building a first app
- **github-connector**: GitHub repositories, issues, pull requests, Actions and webhooks
- **google-connector**: Google Workspace: Drive, Gmail, Calendar, Docs, Sheets
- **hubspot-connector**: HubSpot's REST API
- **imap-connector**: reading and sending the mail of an IMAP and SMTP mailbox
- **location**: one-off and continuous GPS location
- **logging**: logging from an app
- **media-analysis**: uploading large media and analysing it with ffmpeg
- **microsoft-connector**: SharePoint, OneDrive, Entra, Outlook and Teams
- **motion-reference**: the full motion and keyframe syntax
- **notifications**: push and in-app notifications, inbox, channels
- **parallax-overview**: the Parallax UI library as a whole, SEO and share cards
- **payments**: payments, subscriptions, offers and entitlements
- **persistent-state**: saving and loading state: backends, keys, schema changes, database tiers
- **pipelines**: background processing pipelines
- **pitfalls**: the rules behind most failed builds and first runs; read an area's section before writing that code
- **platform-events**: the analytics events an app can read
- **platform-runtime-types**: TOML, run type, name conversions, exceptions
- **product-design**: what each kind of app must contain and how it must look
- **profiles-and-roles**: user profiles, roles and custom attributes
- **reactive-state**: shared, per-client, per-user and persistent state; instances; scopes
- **regions**: server, data and AI regions and the region policy
- **scaling**: instances, shards and cells for many users
- **sdk-cpp**: the C++ client SDK, from desktop tools to microcontrollers
- **sdk-dotnet**: the C# client SDK for a program outside the app
- **sdk-flutter**: the Flutter and Dart client SDK
- **sdk-rust**: the Rust client SDK
- **sdk-typescript**: the TypeScript client SDK for a program outside the app
- **secrets**: secrets and credentials
- **session-issues**: how warning and error logs become named session issues
- **signatures**: eID document signing and step-up authentication
- **slack-connector**: Slack workspaces, messages, files and events
- **sso**: enterprise single sign-on
- **staging**: separate test apps, only when the person asks for one
- **store-publishing**: Google Play and App Store
- **styling-and-motion**: Crosswind classes, theme tokens, colour tokens and motion
- **tailwind-divergences**: where Crosswind deliberately differs from Tailwind v4
- **tailwind-reference**: every Tailwind utility Crosswind supports
- **telephony**: SMS and phone calls
- **teleport-binary**: the Teleport binary message format
- **teleport-schema**: the Teleport message schema and how it evolves
- **theming**: IkonTheme: palettes, dark mode and design tokens
- **ui-api-reference**: the parameters every component shares; where signatures are
- **ui-components**: every UI component: layout, inputs, overlays, drag and drop
- **unusual-use**: unusual use, app.Guard
- **user-data-erasure**: what the platform erases when an account is deleted, and the app's part
- **utilities**: retries, embedded resources, fuzzy matching, logger providers
- **whatsapp**: WhatsApp messaging


## Playbooks

A whole job's procedure, `docs/Ikon.Agentic.Docs/playbooks/<slug>/SKILL.md` with its files beside it; read it before planning:

- **autopilot**: Act on feedback and issues against intent.md.
- **cad**: Manufacturable CAD for a physical product on the developer's computer: exact B-rep solids in build123d with holes, threads, fits, STEP files, drawing sheets and a web GLB. For a visual mesh model or a Blender scene use `modeling`.
- **convert**: Convert, port or migrate an existing web app (Lovable, Replit, Next.js, React and Tailwind) into an IKON app, from a folder, zip, repository link or live site, or when a brief names an export under reference/.
- **modeling**: Model a physical product or assembly in 3D in a live Blender scene on the developer's computer, with real fits, then export a glTF digital twin with an explode animation. For STEP files and drawings use `cad`.


## API Signatures

Public types are in `docs/Ikon.Agentic.Docs/api/`, one file per namespace (`Ikon.App.md`; `-2`, `-3` parts in `_index.md`); they win over a guide. `IkonBackend` is not there: the guides that use it show its calls. Types are indented two spaces, members four. A long match prints `[Omitted long matching line]`: read the file.
Database in a handler: `await using var conn = await app.DatabaseAsync(); await conn.OpenAsync();`; without `app`: `AppServices.Instance.OpenDatabaseAsync()` (already open; no `app.Services`).


## Code Patterns

`ikon docs <pattern-name>` prints a tested pattern (`docs/Ikon.Agentic.Docs/patterns/`); `_start` maps request words to them.

<!-- ikon-user-content-below -->

## What this app is for

Every C# example the platform's docs show is code this app compiles and, where it can, runs. The
docs quote it through `<!-- ikon-example: <id> -->` markers over a fence the docs build rewrites
from the matching `#region example:<id>`, so an example cannot drift from the API without failing
the build. `docs/specs/app-developer-docs-spec.md` (repo root) is the authority on how the
docs, their examples and their gates fit together — read it before changing how examples are
written, named or checked.

- `Patterns/` holds the patterns (`Ikon.Agentic.Docs/content/patterns/*.md`), one gallery demo each.
- `Examples/` holds the examples the docs quote, one file per doc: `AgentGuides/<Guide>.cs`, or
  `Guides/<Guide>.cs` for the guides merged in from the library guides, `Shared/` for one several docs
  quote. `ExampleGallery` renders every one that draws something as an "Examples" demo;
  `AgentGuideExamples` is the "Agent guide examples" demo, split across the agent guide files.

`PatternRenderSmokeTests` in `Ikon.Agentic.Test` renders every gallery demo headlessly and fails
one that throws, shows nothing a person can see, or draws a node type this app's frontend cannot
render (the spec's "What a gallery demo must show"), and
`ExampleTests` runs the examples whose worth is in running them (the theming moods, a
Teleport round trip, the value-mutation catalogue). Every AI service this app constructs runs on
its in-process mock (`GalleryMocks`, `ImplementationSelector.UseMocks`), so no render and no button
press ever calls a provider or costs anything; the examples that call one run when their button is
pressed, and the smoke test presses them all.

Change what a region contains and the doc that quotes it changes with it. Moving a region between
files changes nothing in any doc: the markers match by id.
