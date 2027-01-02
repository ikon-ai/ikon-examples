# Heirloom

> How the Heirloom app works today. Read it before changing what may go into a book, what the interviewer may ask, who may read, or what is kept.

Somebody tells their life aloud. An interviewer with a warm voice asks one short question at a time, and what the teller says becomes a book in their own words: chapters, pull quotes, a timeline of the years, and pages that print. Every sentence of the book is made only of words the teller said, and a tap on a sentence shows the spoken words it came from. The family reads the book by a link and can leave a question for the next sitting. A book is told in one of five languages: English, Finnish, Swedish, German or Spanish.

## Pages

Every person has an instance of their own (`SessionIdentity` is the user id), so nobody else is ever in the instance that hears a story, and all of one person's pages show the same book and the same sitting. A visitor who has not signed in is a user of their own as well.

- **First page.** Without a book of their own, a person sees the cover of the sample book, sentences from it that fade in one after another, "Begin", and the five languages to choose from. With a book they see their own cover, "Tell some more", "Read my book", the link for the family, and the questions that readers have left, each with "Remove". A visitor who has not signed in is told what the book is tied to: before the first sitting the page says that the book will stay with this browser on this device and offers "Sign in" (`ClientFunctions.LoginShowAsync`), and once a guest has a book the page says that it is tied to this browser and to print it for a copy. A guest's book can't be moved to an account: signing in opens the account's own book, so sign-in is not offered beside a guest's book. While the book is being read from the database the page says so, and when it can't be read the page says that and offers "Try again".
- **A sitting.** The question in large type, and one round button that stays in the same place at the foot of the page. A tap opens the microphone, and a tap closes it. Below the question: "Hear it again", "Another question", and "Type instead", which opens a field for an answer of up to 2,000 characters. "Put it in the book" rests while something is being written down, and the same words sent twice under one question go into the book once (`Interview.Takes`). The sentences written down in this sitting appear under the question, the newest five. "That's enough for today" ends the sitting. It can't be pressed while the microphone is open or something is still being written down, and the page says why.
- **The book.** The front with the name, how many sittings it was told in and when; the chapters in the order of a life, each with its paragraphs and, after the first paragraph, its pull quote if it has one; "The years"; and a last paragraph that says how the book was made. The front and that paragraph say "told" and "in your own words", not "told aloud" and "said", because an answer may have been typed. A tap on a sentence or on a year opens the spoken words behind it. A book without a name on its cover asks its teller for one, and "Change the name on the cover" opens the same field again. At the end of the teller's own book stand the sentences they took out, each with "Put it back".
- **Print.** The same book as A5 sheets: a cover, a title page, the chapters, the years, and a last page. "Print" opens the browser's print dialog, and only the sheets print.
- **The sample.** The book of Elsie Marrow, who is invented and labelled so. It is in English whatever the page's language. It needs no microphone and no sign-in, and it goes through the same rule as every book. `?show=sample` opens it, and `?show=sample-print` its printed pages.
- **A reader's page** (`?book=` with an invitation). The book as readers get it, "Print", and a form to leave a question. An invitation that opens nothing says "private or gone"; a database that can't be read says to try again. A teller who opens their own invitation is one more reader of it there.

A sitting is kept in memory. When the instance restarts, the sitting is over, and everything that was said and saved is in the book.

The app sets no limit of its own on how many instances run at once (`MaxInstances = 0`, `MaxInstancesPerUser = 0` in `ikon-config.development.toml`), so a link that many relatives open is not refused. Guests from one address may have 60 running (`GuestInstancesPerAddress`). `MaxShards` stays 1: all pages of one person belong to one sitting.

## Languages

`Rules/Tongues.cs`, `Rules/Texts.cs`. A book has one language. A person without a book gets the language of their browser when it is one of the five, and English otherwise, and can choose another on the first page. The choice is saved with the book, and it can't be changed once the book has a passage, because a book in two languages would be asked about in one.

The book's language decides the words on its teller's pages and on its readers' pages (`Texts`, 171 texts in each language), the interviewer's own questions (`Ready`), the voice that says them (`Tongues.Voice`), the language the recognizer is told, and the language the models are told to keep and to ask in. English speaks plainly, Finnish and Swedish say "sinä" and "du", and German and Spanish say "Sie" and "usted". The translations were written with the app and have not been read by native speakers. The screens that the platform draws while a page connects are in English.

What is the same in every language: the rule of the book below, the order of the interview, the limits and what is kept. What differs is said where it differs: sounds of thinking, the words for "not", years said in words, what a number counts, and what a follow-up question is held to.

## The rule of the book

`Rules/Faithful.cs`. A sentence of the book may only leave spoken words out.

- Text is read as words (`Rules/Words.cs`): letters and digits, in lower case, with an apostrophe inside a word. Capital letters and punctuation are free.
- `Faithful.Trace` finds a sentence's words among the spoken words, in order, and returns the shortest stretch that ends where all of them have first been spoken. A sentence with a word that was not spoken, or with words in another order, has no trace.
- `Faithful.Hold` takes a tidied passage. Every sentence must have a trace that begins after the trace of the sentence before it. Together the sentences must keep at least 60% of the spoken words, not counting sounds of thinking. Each language has its own list of those (`Words.Fillers`), because a sound of one is a word of another: "um" and "er" are words in German. There may be 60 sentences at most, of 80 words at most. If any of this fails, nothing of that tidying is used.
- A tidying may leave out sounds of thinking, repeats and whole stretches, but never a "not": `Words.IsNot` knows the words of each language (English "not", "never", "no" and every word that ends in "n't"; Finnish "en", "et", "ei", "emme", "ette", "eivät" and the words they are joined to, such as "ettei" and "eikä"; Swedish "inte", "aldrig"; German "nicht", "kein", "nie"; Spanish "no", "nunca"). The ones said within a sentence's stretch must all be in the sentence, in order; one said twice in a row, as a speaker does who starts again, counts once. A "not" that no sentence kept may not stand right beside a kept stretch either, because German and Swedish put it last ("Ich liebte ihn nicht"). A tidying that fails this is not used, so "I did not love him" can't become "I did love him".
- `Faithful.Plainly` is the app's own tidying, used whenever a model's is not: the words cut into sentences at each full stop, question mark and exclamation mark, or after 80 words, without sounds of thinking. It adds nothing, so it always keeps the rule. A full stop after a number of one or two figures ends no sentence when a small letter, a figure or a month follows, or in German one of a few nouns an ordinal is said of ("12. toukokuuta 1950", "3. Mai", "3.5.1950", "im 2. Weltkrieg"), and neither does one after a title before a name ("Dr. Müller", "Mr. Smith", "Sr. García").
- Each sentence is stored with the numbers of the first and last spoken word of its stretch. The dialog that a tap opens on the teller's own page shows the whole passage as it was spoken or typed, with that stretch marked, the day, and the question that was asked. What a sentence left out is therefore always there for the teller to read.
- What was said is stored as the recognizer wrote it and is never changed. The teller can take a sentence out of the book, and put it back from the bar that follows or from the list at the end of their own book; taking it out changes nothing of what is stored.
- A sentence that was taken out is gone for readers everywhere (`Books.ForReaders`): its stretch is cut from the passage that a reader's page gets, together with the words between it and the sentence before it, which led up to it, and after the last sentence whatever trails. A tap on the sentence beside it therefore shows nothing of it. The sentences that are left are numbered again, and a passage that can't be cut safely, or has no sentence left, is not given to readers at all.

A sentence also gets the following. A model proposes the chapter, the place and the pull quote, and rules decide whether the proposal is used. The year comes from rules alone.

- **Its chapter** (`Rules/Chapters.cs`): one of nine, in the order of a life. A model names one for each sentence; a name that is none of the nine becomes the chapter the question was about.
- **Its year** (`Rules/Years.cs`): a year from 1850 to this year that the sentence itself names, as figures ("1952") or as an English speaker says it ("nineteen fifty two", "two thousand and three"). A year in words counts only at the start of a sentence or after a word that leads to a date ("in", "since", "by"), so "I was nineteen, twenty maybe" names none. A number that counts something is no year: one beside a sign of money, or followed by a word from a list for each language of money and of things people count ("two thousand pounds", "2000 markkaa", "1900 Menschen"). The lists are short, so an amount of something else ("2000 bricks") is still read as a year. A decade is no exact year either: Finnish "1950-luvulla", Swedish "1950-talet" and Spanish "los años 1950" give none, like English "1950s" and German "1950er". Years in words are read in English only. In the other languages only a year in figures counts; a recognizer that writes a spoken year out in words, as Deepgram did with a Finnish one, leaves that sentence out of "The years". Sentences with a year make "The years", in order.
- **Its place** (`Places.Hold`): what a model names is kept only if the sentence contains it as up to four whole words, the first of them with a capital letter.
- **Whether it is a pull quote** (`Quotes`): the first sentence of a passage that a model marked and that has 5 to 28 words. A chapter shows the first such sentence that readers may see.

## The interview

`Rules/Asking.cs`. C# decides what kind of question comes next (`Interview`), and a model only ever writes a follow-up where C# asks for one.

- A sitting begins with a reader's question if one waits. Otherwise it opens the chapter with the fewest sentences whose opening question has not been asked, in the order of a life: a first sitting begins with childhood. A question from an earlier sitting counts as asked only if it was answered. When every chapter has been opened, the interviewer asks for more of each in the same way.
- After an answer comes a follow-up, up to three on one subject. The fourth answer is followed by the opening of another chapter, never the one most of the answer went to.
- The readers' questions are read from the database when a page of the teller opens and when a sitting begins. One that a sitting learns of after it began is asked after the subject in hand has had two answers.
- "Another question" opens another chapter. A reader's question that is passed over this way goes to the end of the line, unless it has been deleted meanwhile.
- A follow-up that a model wrote is asked only if `Asking.WhyNot` passes it. In every language: 3 to 24 words; one question mark, at the end (Spanish may open with ¿), and no other sentence; no figure that is not in the answer it follows; no capitalised word after the first that is not in that answer, because a name from earlier in the book may be somebody else's; and not a question that was asked before.
- In English a capitalised word has to be in the answer as it stands (days, months and "I" aside). In the other languages it has to begin like a word of the answer for all but the last two letters of the shorter of the two, so that "Helmin" is taken for "Helmi" and "Pekan" for "Pekka" (`Asking.IsFormOf`); the polite "you" of each language is let through. This compares spelling and knows no grammar. In German every noun has a capital, so there a question can only name things the answer named.
- In English only, the rules also compare words: not two questions joined by "and"; none of a list of ways to presume an answer or a feeling ("you must have", "wasn't it", "how sad"); and every other word either one from that answer (endings aside: "clocks" covers "clock") or one of 233 plain words of asking (`AskingStems`: what, where, look, smell, remember, people, year), so that a question describes nothing the teller did not, and "or" is not among them, so a question can't offer the answers unless the teller said "or".
- In the other four languages those comparisons would fail on every inflected word, so they are not made. A second reading by a model takes their place (`PresumesAsync`): it gets the answer and the question and says whether the question states or takes for granted anything that is not in the answer, guesses a feeling, offers choices or asks two things. It is told to refuse when unsure, and a reading that fails, takes more than 8 seconds or is not allowed by the day's count refuses as well.
- A question that the rules or the second reading refuse is written once more, with the reason. A moderation model has to pass a question too. When the second fails as well, the moderation model refuses it or can't be reached, or a question does not come within 8 seconds, the interviewer asks one of its own twelve follow-ups (`Ready.FollowUps`), most of which are about a person, a place, a year or what something was like to the senses.
- Neither the rules nor the second reading make a question a good one. In English a question made of the teller's own words can still join them in a way the teller did not. In the other languages the second reading is a model's judgment: in the Finnish runs below it passed one question that made little sense and refused fair ones.
- The model gets what the teller has just said, between « and », and the earlier questions. Those marks are taken out of what the teller said. After a long telling it gets the last 3,000 characters of all its pieces.
- A follow-up that a model wrote is stored with the answer it brought, together with the id of the passage it was written from (`asked_from`), because it is made of that passage's words.

## A stale press

Every press from a page carries what the page showed: the number of the book, which changes when the person's data is deleted, the id of the sitting, and for "Hear it again" and "Another question" the number of the question (`Moment`). A press for a sitting that has ended, a question that has been replaced or a book that has been deleted does nothing. Talking that began in a sitting which is over by the time its words are there is not put into the book, and the page says so.

Every late result carries what it was made for and is dropped when that has moved on. A telling keeps the number of the question that was on the page when the microphone opened (`Telling.Question`), and "Put it in the book" sends the number the page showed. Tidying an answer and writing its follow-up take seconds: when the teller has asked for another question meanwhile, the answer still goes into the book under the question it answered, but it brings no question (`Interview.AnsweredAt`), so the one the teller asked for stays. A typed answer whose question has been replaced by another page is not taken, and stays in its field. No question is put either when the sitting has changed or the teller has begun to talk again. "Stop sharing" and a new name compare the book's number before they write, like every other press.

## The microphone

`HeirloomApp.Listen.cs`, `Rules/Take.cs`. The app collects the sound itself, as one channel at 16 kHz when the microphone's rate is a multiple of that.

- Talking is heard in pieces. A piece is at most 90 seconds long; once it has 72 seconds, it ends at the first pause of 0.35 seconds, so that the cut falls between words. When the teller talks through all of the last 18 seconds without a pause, the cut can fall inside a word, and the recognizer may then lose a word or two at the join. The teller can talk for as long as they like: when a piece ends, the next begins.
- Each piece is counted in the database when it begins. It goes to the recognizer when it is full or the microphone closes, and only if the count allowed it. A piece shorter than 0.4 seconds, or with less than a tenth of a second of sound in it, is counted and not sent.
- A microphone that hears no sound for a minute is closed (`Take.QuietFor`, counted across pieces): the telling ends, the page says so, and the browser is told to stop its capture. A sample below 0.01 counts as no sound, which a microphone with noise suppression sends between words; a noisy room without it can keep a microphone open, and then the day's 120 pieces are the limit.
- Pieces are written down one after another, in the order they were said. What the page says about a telling and whether a question follows is decided once, at its end, from all its pieces (`Rules/Telling.cs`): when anything of it is in the book, the interviewer asks the next question, whatever the last piece held.
- A microphone can't be opened outside a sitting: the piece is not counted, and the page says to begin a sitting.
- When a page closes with its microphone open, what it had collected is still written down and kept.
- When the microphone opens, the interviewer stops talking at once, and no line starts while a microphone is open.
- When the browser refuses the microphone, the page says so and opens the field for typing.
- A piece that the recognizer fails on, or that holds no words, is not in the book. The page says so once, at the end of the telling: that the interviewer heard no words when nothing of the telling was heard, that it did not catch it when the recognizer failed on all of it, and when a part was missed, that what it heard is in the book and the missing part should be told again. A silent piece in or after a telling that was heard is not mentioned. What the day's allowance refuses is said once for a telling as well.

## Who may read

- A book is its teller's alone until the teller presses "Make the link". That has a moderation model read every passage it has not read yet (40 for one press), and gives the book an invitation of 20 random characters. "Stop sharing" takes it away; a later invitation is a new one.
- Whoever opens the link gets, from the database: the name on the cover, the sentences that the teller has not taken out and that come from a passage the moderation model passed, the spoken words of those passages without the stretches of sentences that were taken out, the interviewer's questions, and the readers' questions that those passages answer. A follow-up question that a model wrote from an earlier passage is left out unless readers get all of that passage: one written from a passage with a sentence taken out, or from one the moderation model did not pass, would repeat its words. The sentences that were taken out are read from the database only to cut their words, and `Books.ForReaders` keeps nothing of them. Nothing else of the teller stays in a reader's instance.
- The teller's own pages show every sentence of their own. Those that readers don't get have a dotted line under them, the link's dialog says how many there are, and "Check again" has the moderation model read those it has not read yet. A sentence from a passage that the model refused stays hidden from readers. The button is there only while a hidden sentence comes from a passage that no check has read.
- A passage is read by the moderation model when it is written down. A passage that could not be read, because the model failed twice, gave no scores, or the day's allowance was used up, is "unchecked", and no reader gets it. The limit is 0.5 for every category (`Friendly.Limit`), above what a chat would use, because a life may speak of war, illness and death.
- The name for the cover is read by the moderation model before it is saved. A name that is refused or can't be checked is not saved, and the page says which.
- A reader leaves a question with a first name. `FamilyQuestion.WhyNot` refuses a name without letters, a question of fewer than two words, and anything with a link or an address. The moderation model then reads name and question together; refused or unchecked, it is not passed on. The statement that writes it looks the invitation up again, so a question can't land on a book that has stopped being shared, and a book takes 12 waiting questions. The teller sees a question on their next visit or the next time a sitting begins.
- "Make the link" on two pages at once ends with one link: the statement gives the book an invitation only when it has none and returns the one it has.
- A page that already shows a shared book goes on showing it after its teller stops sharing, until the page is reloaded. When the teller deletes their data, the pages that show the book stop at once, in every instance that hears of it (see "What is kept").

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Deepgram Nova-3 | the teller's voice, a piece at a time | neither sound nor words, and trains on nothing |
| Anthropic Claude Haiku on Amazon Bedrock, in the EU or else the United States (`pass.Regions`) | what the teller said or typed, as text, the earlier questions, and outside English each follow-up with the answer it follows | nothing, and trains on nothing. The same model's route without a region keeps calls for 30 days, so it is never used |
| OpenAI moderation | what the teller said or typed, the name for the cover, every follow-up a model wrote, and a reader's question with their first name | nothing |
| Azure Speech, in the EU | every question the interviewer says, a reader's question among them | nothing, and trains on nothing |

"About", on every page except the printed one, says the same in plain words.

The story, the questions about it, the name, the field for typing and the family's link are marked as private on every page that is not the sample (`UIViewNode.PrivateProp`). The platform leaves such a node out of the text that its tools and agents read, and paints it grey in the picture of the page that its feedback button sends. The log has no word that anybody said, typed or that a model wrote, and no invitation. It names a person by user id, an invitation by the beginning of its hash, and a failure by the name of its type.

## What is kept

Everything about a person is in database tables. The app keeps no per-person state in files.

- `heirloom_book`: for a teller, the language of the book, the name on the cover and the invitation while the book is shared.
- `heirloom_said`: each passage as it was written down or typed, its sitting and day, the interviewer's question it answered or the id of a reader's question, the id of the passage a written follow-up came from, and what the moderation model found.
- `heirloom_sentence`: each sentence, where its words are in its passage, its chapter, year, place, and whether it is a pull quote or was taken out.
- `heirloom_question`: a reader's question, with the reader's user id and the teller's.
- `heirloom_used`: how much a person has used today and yesterday of what costs money.
- `heirloom_forgotten`: that somebody deleted their data and when, and whether their account itself was erased, under a hash of their user id. The mark goes the first night after it is a day old; the mark of an erased account stays for 90 days.
- Files: the interviewer's own lines as sound (`voices/`). They hold nothing that a person said.

The teller's voice is not kept anywhere: a piece of sound is in memory until it has been written down.

A passage is shown on the page as soon as it is written down, and is saved in the background, with up to eight attempts over about three minutes. Until it is saved the page says "Saving what you said". When all attempts fail, the passage stays in the book on the open pages only, and the page says that.

"Delete my data" is under "About", on every page except the printed one, for people who have not signed in too, and the deletion of an account runs the same code (`EraseUserDataAsync`). It deletes the person's book with everything said for it, its invitation, the questions readers left on it, and the questions the person left on other people's books; nothing of anybody else's. A passage or a name that was begun before the deletion is not written after it: `Rules/Keeping.cs` refuses it in the person's own instance, and every statement that adds a passage, a name, a language or a question checks the mark in `heirloom_forgotten`, so no other instance adds one either.

The deletion of an account is run by the platform in an instance that is not the person's own. That instance deletes the rows, writes the mark with "erased", and tells the app's other instances by a signal (`SomebodyForgotten`). The person's own instance then empties the book and the sitting it has in memory, and every instance takes the book off the pages that read it by its link; "Delete my data" sends the same signal. When a signal is missed, the instance looks the mark of its own person up again, and it does the same when the database refuses a save. Nothing is saved under an erased id afterwards, whenever it began: the statements refuse it while the mark is there, `Rules/Keeping.cs` refuses it in the instance, and a sitting can't begin. A page that reads somebody else's book and missed the signal shows it until it is reloaded.

When a reader deletes a question that was already answered, the answer stays in the teller's book, and the dialog of its sentences says that the question was removed. A teller's instance that already holds a reader's question in memory goes on showing it, and the interviewer can still ask it, until the teller's next visit or the next sitting begins; what is asked that way is stored only as the question's id, never as its words.

Every night the app deletes the books that neither their teller nor a reader has opened for 90 days, with their passages, sentences and questions; questions that were left more than 90 days ago and never answered; the counts from before yesterday; and the old marks (`CleanUpAsync`).

## What a day may cost

For each person and UTC day (`Rules/DailyLimit.cs`): 120 pieces of talking, 400 things a model writes or reads (the tidying of a passage with its safety check, each writing of a follow-up question, its second reading outside English, the check of a name, each passage read again for a link), 200 questions made into sound that a model or a reader wrote, 10 links, and 10 questions left as a reader. Each is counted in the database in one statement, whose result decides whether the person gets it. When a count can't be saved, the paid service is not used, and the person is told that it is not ready, not that the day is used up. "Delete my data" keeps the counts, or deleting would lift the limit.

When the day's 400 are used up, or that count can't be saved, a typed answer is not taken and stays in its field. A spoken piece, which has been written down by then, goes into the book in the app's plain tidying and unchecked, and the page says so. "Check again" in the link's dialog has such a passage read on a later day.

The interviewer's own lines are kept as sound files, so each is paid for once. In local runs on 26 December 2026, about thirty answers, most of them typed and five spoken, with their questions said aloud, cost 0.06 credits together, three quarters of it for the voice.

## The picture

The pages are C# UI. `frontend-node/src/lib/heirloom` holds two small things the browser has to do itself: the button that opens the print dialog, and the sentences of the sample that fade in on the first page. Neither decides anything.

`Rules/Pages.cs` decides what a printed sheet holds: 27 lines of 48 letters (32 in a pull quote), a chapter on a new sheet, a paragraph that goes on over the sheet a sentence at a time, and that moves to the next sheet whole when not even its first sentence fits under what the sheet already holds, a pull quote that is never split, no single line left alone at the top of a sheet, and the last year never alone on one. The print page draws its type in proportion to the sheet, so a line in the rules is a line on paper as near as the typeface allows; the count of letters is an estimate, and a line of wide letters can wrap earlier than counted.

The colours are in `branding/brand.md`, in the theme in `HeirloomApp.cs` and in `heirloom.css`, and they must match.

## Measuring

Every piece of talking that is written down adds one line to the log with its length and how long the recognizer took, every passage one line with how many sentences it became and whether the model's tidying was used, and every telling one line with the kind of the next question and the seconds from its last words to that question.

The figures below were measured before the "not" rule, the choice of Amazon's routes and the end-of-telling logic were added, and have not been measured again.

In local runs on 26 December 2026, in English: a piece of 15 seconds was written down in 3.0 seconds and one of 21 seconds in 4.5; the next question was on the page 3.0 to 6.5 seconds after the words were there, 4.0 on average over 22 passages; the model's tidying kept the rule for 21 of those 22 passages; with the rules as they are now, five follow-ups in a row were the model's, three of them at its second attempt; and the pages drew 60 frames a second at 1440 by 900 and at 390 by 844.

In Finnish, the same day, over 16 passages (15 typed, one spoken with a synthetic voice): the model's tidying kept the rule for every passage; 13 answers called for a follow-up, 12 of those were the model's and one was the interviewer's own; of the 17 questions the model wrote, the second reading refused 5; the next question came 2.7 to 9.0 seconds after the words, and 13.9 and 20.7 seconds twice, when a question was written a second time. Read afterwards, 11 of the 12 questions asked made sense and one did not.

The printed pages were rendered to a PDF with a headless browser: 12 A5 pages for the sample, the cover without a margin, one sheet a page, numbers from 3 on the chapter pages.
