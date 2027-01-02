# private/

Files only the app's code reads: prompts, rules, datasets, templates, models. Nothing here is ever
served to a browser.

- Read one with `app.Files.Private.ReadTextAsync("rules.md")`. Code that needs a real file path,
  such as a library that opens files itself, finds this folder at `app.PrivateDirectory`.
- Private means the app never serves these files. They are still committed to the app's
  repository, so anyone who can read the repository can read them. Never put keys or passwords
  here; use the app's secrets.
- The app cannot change these files while it runs. Files it writes with `app.Files.Private` go to
  private cloud storage, never into this folder, and must use paths that are not already here.
- Binary files are kept out of git automatically: git stores a small `.ikonasset` pointer.

The app cannot read or list this README through `app.Files`.
