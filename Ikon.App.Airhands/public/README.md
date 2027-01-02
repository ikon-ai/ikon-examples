# public/

Files a browser loads: images, fonts, video, downloads. Each one is served at its path, so
`public/hero.png` is `/hero.png` in the app.

- Show one with `view.Image(src: "/hero.png")`, or read it in code with
  `app.Files.Public.ReadBytesAsync("hero.png")`.
- Anyone with the URL can load these files. Put files only the app's code reads in `private/`.
- The app cannot change these files while it runs. Files it writes with `app.Files.Public` go to
  cloud storage, never into this folder, and must use paths that are not already here.
- Binary files are kept out of git automatically: git stores a small `.ikonasset` pointer.

This README is not served, and the app cannot read or list it through `app.Files`.
