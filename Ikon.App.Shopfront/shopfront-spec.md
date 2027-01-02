# Shopfront

> How the Shopfront app works today. Read it before changing the pipeline, what the AI may say or touch, or how the pieces are drawn.

One phone photo of a product becomes a campaign of six pieces that belong together: a hero picture, a square post, a tall story, a banner, a shop page and a moving ad.

## Rooms and pages

Each campaign is an instance of its own, chosen by `?room=`. A page without a room gives itself one before it connects (`frontend-node/src/lib/wall/room.ts`). An empty room shows the ready examples. A change to an example makes it the room's own campaign. A page with `?shop=` shows only a published shop page.

## From photo to campaign

`MakeAsync` in `ShopfrontApp.Make.cs` runs the steps and the page follows them:

1. A moderation model checks the photo before anybody sees it, while a fast model says what is in it. People, unreadable photos and photos without a product are refused with one sentence. A stronger model then reads what is in the photo and refuses goods that must not be advertised, such as weapons, drugs and tobacco. Its answer is awaited before the campaign is made.
2. A segmenter finds the product by its name and by its place. When it is late or finds nothing, an older one starts beside it. When the answers differ clearly, a model picks the one that holds the whole product and nothing else. At the same time the director chooses the idea, the voice, the typeface, the shape and the colours.
3. The words are written and the four scenes are painted at the same time. The pieces are complete without scenes, in the campaign's colours, so when a scene is late or refused, only that scene is missing.

## The product stays true

`Campaigns/CutOut.cs` makes the product from the photo's own pixels. The models that paint scenes never get the product. They paint empty places, and the browser puts the product in with a shadow that follows the light in the photo. A scene with people, words or other goods in it is not used.

One case needs a model to touch the product: empty clear glass, through which the old room would be seen. `Campaigns/Likeness.cs` compares the outline and the colours with the photo, and then a second model looks at the product in front of coloured squares. If anything differs, the photo's pixels stay. Glass with a label on it is never touched. The panel of each piece says which case it is.

## The words

`Campaigns/Script.cs` holds every prompt. The writer gets only what is seen in the photo and what the person said about the product. `Campaigns/Claims.cs` finds numbers, prices and boasts that aren't in those facts, and a model reads the words once more. A line that fails is written again, and if it still fails a plain line about the product takes its place. At the same time a moderation model reads all the new lines at once, so this check takes no time of its own. A line that it refuses, or that nobody could check, becomes a plain line too. What was seen in the photo is checked before the campaign is made, because the plain lines rest on it.

The words are never in the pictures. `frontend-node/src/lib/wall/draw.ts` sets them, on the wall and in the downloads alike.

## Changing a campaign

A wish becomes a plan: which lines, colours, scenes and languages it is about (`Script.Plan`). `Campaigns/Change.cs` applies only those and leaves the rest as it was. The look changes at once and the words follow, both in one step of `Campaigns/History.cs`. A step is a whole campaign, so undo puts back the one before. A line that somebody writes by hand while a wish is being written stays as they wrote it. The others in the room see the words of a wish only after they are checked.

## Downloads and the shop page

The browser makes the files (`files.ts`) from the same drawing at full size. The server first enlarges the scenes, only when somebody takes them, so that a campaign that nobody downloads stays cheap. Pictures with a generated scene carry the IPTC mark which says that AI made a part of the picture.

A shop page (`ShopPage` in `Project.cs`) holds only what it shows, as it was when it was put online: the cut-out, one scene, the price and six lines in each language. The photo and what the maker told never go to its visitors. It is marked as a preview and takes no orders.

## Limits and data

`Campaigns/Allowance.cs` lets one person start 6 campaigns and make 60 changes a day. A campaign costs about 0.15 dollars of AI, and a change 0.03 to 0.10, more when it paints all the pictures again in many languages.

`Campaigns/Cabinet.cs` keeps the campaigns: the words in private files, the pictures in public ones with addresses that can't be guessed.

- The person who made a campaign can delete it with its pictures and its page. Whoever wrote a comment can delete it.
- "Delete my data", in the menu of campaigns, is there for guests too. It removes a person's name, comments, hearts and campaigns with the same code as `EraseUserDataAsync`. Only today's count of campaigns and changes stays, or deleting would lift the limit.
- A room can be open while its maker deletes everything in another one. The deletion leaves a mark for a week, and an open room looks for marks after each write and when somebody joins. A picture that arrives after its campaign has gone is deleted at once.
- Every Monday what nobody has opened or changed for 90 days is deleted. Opening the room or its shop page counts.
- A name next to a comment is read by the moderation model and by a second model, because the first hardly reacts to a bare name.
- The log has ids and reasons, never the words of an ad.

The photo goes to the moderation model, to the services that cut out the product and to the language models that describe it, and the first page says so. The painters get only a description of the place around the product, and neither of their companies trains on it. The one exception is unlabelled clear glass, whose cut-out goes to `GlassCleaner`. These services may keep what they get for a while after a campaign is deleted here, which the page and the dialog say. The company of the segmenters does not say whether it trains on what it gets. `ikon model list` shows each model's terms, so read them before you change a model.

## To make it your own

- `Campaigns/Piece.cs` and `PIECES` in `campaign.ts`: the pieces and their sizes. `draw.ts` sets how each one looks.
- `Campaigns/Look.cs`, `type.ts` and `fonts.css`: the typefaces and shapes to choose from.
- `Campaigns/Script.cs`: how the director thinks, how the writer writes and what isn't sold here.
- `private/examples` and `public/examples`: the campaigns on the first page. `scripts/keep-example.py` makes one from a campaign in the app.
- `branding/brand.md` and the theme in `ShopfrontApp.cs`: the app's own look.
