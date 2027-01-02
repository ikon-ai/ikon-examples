"""Writes app/Ikon.App.Signed/Songs/english.txt.gz: how many syllables an English word has and what it rhymes with.

One line for each word: the word, its syllables, and its endings from the last stressed vowel on. Get cmudict.dict from
https://github.com/cmusphinx/cmudict and run:

    python scripts/make-rhymes.py <cmudict.dict>
"""
import gzip, re, sys
from pathlib import Path

words: dict[str, tuple[int, list[str]]] = {}
for row in Path(sys.argv[1]).read_text(encoding="utf-8").splitlines():
    name, *sounds = row.split("#")[0].split()
    name = re.sub(r"\(\d+\)$", "", name)
    if not re.fullmatch(r"[a-z][a-z']*", name):
        continue
    vowels = [i for i, s in enumerate(sounds) if s[-1].isdigit()]
    if not vowels:
        continue
    plain = [s.rstrip("012") for s in sounds]
    stressed = [i for i in vowels if sounds[i][-1] in "12"] or vowels
    endings = ["-".join(plain[stressed[-1]:])]
    # A long word may also rhyme on its weak last syllable: memory and see
    if len(vowels) >= 3 and stressed[-1] != vowels[-1]:
        endings.append("-".join(plain[vowels[-1]:]))
    count, known = words.get(name, (len(vowels), []))
    words[name] = (count, known + [e for e in endings if e not in known])

text = "".join(f"{w} {n} {' '.join(e)}\n" for w, (n, e) in sorted(words.items()))
out = Path("app/Ikon.App.Signed/Songs/english.txt.gz")
out.write_bytes(gzip.compress(text.encode(), 9, mtime=0))
print(len(words), "words,", out.stat().st_size // 1024, "KB")
