# private/

Files only the app's code reads. Nothing here is ever served to a browser.

- `samples/kestrel.txt`, `bramhall.txt`, `sandvall.txt`: the three offers of the ready comparison, from invented companies. A form feed begins a page.
- `samples/*.claims.txt`: what was found in each of them for the ready requirements (`Rules/Samples.cs`), written as a model writes it (`Rules/Claims.cs`). The app proves these claims with the same code as a model's when it starts, and a test does the same.
