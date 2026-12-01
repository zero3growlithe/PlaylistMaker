# Playlist Maker

Windows desktop app that does one thing: build playlists. Browse your drives in a tree, drag music into a list, repair entries that point nowhere any more, save a portable M3U/M3U8 that still works after you move the files.

Built with WPF on .NET 8. No external packages, no telemetry, no installer - one executable.

## Features

**Explorer (left)**
- Lists every ready drive; folders expand lazily, one level at a time.
- Filtered by default to music and playlist files. Tick *Show all files* to see everything.
- Multi-select with Ctrl/Shift, drag the selection into the playlist, or use the right-click menu.
- **Alt+click a folder arrow** collapses that folder *and* every folder below it. Plain click collapses one level (recursive expand is deliberately not offered).
- Keyboard: **Right** expands the selected folder, **Left** collapses it, **Alt+Left** collapses it recursively, and **Left on a folder that is already collapsed selects the folder that contains it**. Up/Down/Home/End move the selection as usual.
- Expanding and collapsing never disturbs the selection - the rows you had selected stay selected, including with Ctrl/Shift multi-select.
- **Enter** adds the selection to the open playlist: music files and playlist files go straight in (a playlist file expands into its entries), and folders ask first whether to take only the files directly inside or all subfolders.
- **Drag rows onto a folder row to move the real files and folders** - hold **Ctrl** to copy instead. The target folder lights up while you hover it and the status line says what a drop will do. Dropping onto a file row means "into the folder that holds it"; dropping on empty space does nothing. A folder cannot be dropped into itself or into its own subfolder.
- **Drag rows out to Windows Explorer** to copy them there (Shift-drag moves them), and **drag files or folders from Windows Explorer into the tree** to move or copy them into the folder you drop them on.
- Name clashes are handled on the spot: *replace what is there*, *keep both* (the incoming item gets a `(2)` suffix) or *cancel* before anything is touched.
- After a move the tree follows the change: the destination opens, a moved folder keeps its expanded branch, the moved rows are selected again (so the next keystroke acts on them), and every playlist entry that pointed at a moved file or into a moved folder is re-pointed - `Ctrl+Z` puts the old paths back.

**Playlist (right)**
- **Tabs**, one playlist per tab. The `+` button adds a tab, double-clicking a tab label renames it (Enter commits, Escape cancels, and clicking anywhere outside the name box also commits), the small **x** closes it, and middle-clicking the tab does the same. Dropping files onto a tab header adds them to *that* tab's playlist - same rules as dropping onto the list.
- The tab name is the default file name when saving; the save dialog can of course change it.
- Closing a tab that still has unsaved work asks whether to save first, and the app asks per tab before it exits.
- Each tab has its own undo history and its own dirty marker (a `*` after the name).
- **Columns**: index, track name, path, album, artist, length and file size. Drag a header to reorder the columns, drag the header edge to resize, and **right-click any header** for a checklist that hides and shows each column (one column always stays visible, and *Show all columns* brings them back). Order, widths and visibility are remembered between launches in `%APPDATA%\PlaylistMaker\settings.json`.
- **Sort...** orders the current playlist by track number (from tags), file name, track name, file size, track length, album name, artist name or **folder order** - each ascending or descending - or shuffles it. Sorting is a normal edit, so `Ctrl+Z` restores the previous order. Ties fall back to the full path so the result is stable, and entries with an unknown length always sort to the end.
- Reorderable list: drag entries around, or move them with the keyboard. Deleting keeps the selection at the same index (clamped to the new end), so repeated `Delete` presses work down a list without re-clicking.
- Accepts drops from the tree, from Windows Explorer, and from the playlist itself.
- Dropping a playlist file pulls in its entries instead of the file.
- Broken entries stay in the list, marked with a yellow **!** and the tooltip *"File not found. Click here to fix."* Clicking it opens a picker where you choose the file itself or a folder to search by name; after one repair you are offered to fix the remaining broken entries with the same folder, optionally recursively.

**Context menu on the tree**
- Music file: *Add to playlist*.
- Folder: *Add to playlist* and *Save as playlist...* - both ask whether to take only the files directly inside or all subfolders.
- Multiple selected music files: *Add to playlist* and *Save as playlist...*.
- **Multiple selected folders: *Save each as playlist...*** - walks the folders one by one and treats each exactly like *Save as playlist*: the folder name is the default file name, the file is written next to the music, and a small dialog per folder offers **Save**, **Skip this folder** and **Cancel all** (Cancel all stops the whole run instead of just the current folder).
- Playlist file: *Add to playlist* and ***Use relative paths*** (see below).
- Folder: ***Generate ID3 tags from file names...*** (see below).

*Save as playlist* additionally asks for the order: ID3 tag track number, **folder by folder**, file name A-Z, file name Z-A, track name A-Z, track name Z-A, or random. *Save each as playlist* asks that once and applies the same order to every folder.

**Folder by folder** writes the tracks of the folder itself first, then the tracks of the first subfolder, then the next subfolder, and so on, depth first - each of those again with its own files before its own subfolders, and file names in natural order inside one folder. A plain file-name sort mixes the discs of a multi-disc release together (`CD2\01 - Intro.mp3` files compete with `01 - Intro.mp3`), which is exactly what this mode avoids. The same mode is in **Sort...**, so an existing playlist can be put back in folder order too.

When you save a single selected folder, the default playlist name is **that folder's name** (sanitised for Windows).

**Theme**

- The toolbar has a **Dark theme** tick box. It swaps the palette of the running app - main window, lists, menus, tooltips, scroll bars and every dialog that is still open - and the choice is written to `settings.json`, so the next start comes up in the same theme.
- The two palettes are `Themes/Light.xaml` and `Themes/Dark.xaml`; they define exactly the same keys. `Themes/Controls.xaml` holds every control style and takes its colours from the palette with `DynamicResource`, which is what makes a swap repaint instead of requiring a restart.
- Both palettes also override the `SystemColors` keys, so the stock templates the app does not restyle (scroll bars inside old controls, a `ComboBox` edit box, native tooltips) cannot fall back to white on a dark window.

### *Import playlist from a text file*

The **Import from text...** button in the playlist toolbar turns a plain list of track names into a playlist:

1. Pick the text file - one track name per line. Empty lines and lines starting with `#` or `;` are skipped, so a pasted `.m3u` works too.
2. Pick the folder the music is in and say whether its subfolders count as well.
3. Set the two similarity lines. Rows less similar than the **yellow** line are highlighted, rows below the **red** line are highlighted harder; both start at 99% and 95% and are remembered in `settings.json`. They can also be moved while the result is on screen, and the rows recolour as you drag.
4. The result window puts every line of the text file next to the file that was found for it, with the percentage and a word about how it was found (*exact name*, *similar name*, *picked by hand*, *not found*). Clicking a found file name opens the picker so you can point that line at another file; right-click a row to skip the line or to use it again. Lines that match nothing are red and go nowhere.
5. **Add ... to the playlist** puts the accepted files in text-file order into a new tab named after the text file - or into the current tab if you untick that box.

Matching ignores case, accents, punctuation, a leading track number and the file extension. A file name that holds every word of the line plus extra ones (`Artist - Title (Official Video)`) scores 98%, so it shows up as a near miss rather than as an identical name, and one wrong letter inside a long name still lands just under the 99% line instead of falling to red.

Two things make downloader-style libraries work:

- **Downloaded names keep their noise in brackets** (`Bitches (128kbit_AAC).m4a`). Every file name is also compared with those `(...)`/`[...]` segments removed, worth at most 99%, so bitrate and language tags no longer stand between a line and its file.
- **A line that puts artists in front of the title is also compared by its title alone** - `Mike Enzo · Roel Schutrups · … - Bitches` against `Bitches (128kbit_AAC).m4a` scores 97%. Both "everything after the first `-`" and "everything after the last one" are tried, so `Artist - Album - 03 - Title` works too. A title-only match can never reach 100%, which is why such rows still come up highlighted and you can confirm them at a glance.

### *Import playlist from a link*

The **Import from link...** button downloads the track names of a playlist and then runs the text import above on them:

1. Paste the link of a **public or unlisted YouTube playlist**, a **SoundCloud set**, or a **Spotify playlist or album** and press **Download names**. Nothing but the names is fetched - no audio, no account, no API key.
2. The window lists what it read, with the count and anything the site truncated: YouTube's page carries 100 rows, SoundCloud long sets need extra requests, Spotify's public embed stops at 50 tracks.
3. **Continue to matching...** writes the names to `%TEMP%\PlaylistMaker\<playlist> (<site>).txt` and hands them to the same options window, matcher and review window the text import uses. The folder, the subfolders and both similarity lines behave exactly as described above, and a new tab is named after the playlist.

Single videos and single tracks work too - they produce a one-line list.

**One window at a time**

A second start of the app does not open a second copy: the running window is restored and focused instead, so two instances can never write the same playlists at once.

### *Generate ID3 tags from file names*

Right-click a folder (or several) in the tree and pick **Generate ID3 tags from file names...** to fill in artist and album from a search term you type once:

1. It asks whether to take only the files directly inside the folders or all subfolders too.
2. It asks what to fill in (**artist**, **album**, or both), **where the search term should be looked for** - the file names alone, or the file names *and the folder names*, the folder that holds the track or every folder above it - and whether to **skip tracks that already have an artist and/or album**. Skipped tracks are not shown at all, so their tags stay as they are.
3. It lists every remaining track: the **file name** (read only, but selectable so you can copy it) next to a **search term** box and an **artist** and/or **album** box.
4. When you confirm, each **search term** you typed is looked for in the file names of the whole selection, ignoring case, and every track that contains it gets the **artist and album that were typed on the same row**. A track that no search term turns up in is left alone, and an empty artist or album box leaves that tag alone.

The search term is deliberately separate from what gets written: typing the artist `Daft Punk` on its own does *not* pull in every file whose path mentions Daft Punk - only the term decides which tracks are touched. Leave the search term empty and that row applies to the file it belongs to (and to files carrying the same name, so the discs of a multi-disc release are covered). Because the artist and album are matched separately, one row's term can supply the artist while another row's term supplies the album for the same track.

With folder names switched on, the search term is also looked for in the folder that holds the track (or in every folder above it), which is how an album that only exists as a folder name reaches all the tracks below that folder without typing anything per track - `...\Daft Punk\Discovery\CD2\07 - Aeroplane.mp3` picks up the term `Discovery` from the folder even though no file name mentions it. Drive letters are never matched.

The options window has two buttons at the bottom, both using the same options:

- **All files at once** - one window with a row per track, exactly as described above.
- **One file at a time** - one window per track, showing the **full path** (read only, selectable so it can be copied) with **Accept**, **Skip file**, **Skip folder** and **Skip all files**. Accept applies the typed artist and album to the file you are looking at *and* to every other queued file whose name contains the search term, and those files leave the queue - so one accept can finish a whole album folder. **Skip file** drops just that one, **Skip folder** drops the rest of the folder it sits in, **Skip all files** stops asking and writes everything accepted so far, and Cancel writes nothing. The **artist and album boxes keep what you typed** as you move from file to file, so an album is typed once and then accepted track by track - **Clear artist/album** empties them, while the search term box is emptied for every file. The header keeps count of how many files are left and how many tracks are lined up for writing.

The longest matching search term wins (`Daft Punk Alive` beats `Daft Punk` for the same file), and a value that is already in the tags is not rewritten. Only **MP3** (ID3v2, and ID3v1 when the file still carries one) and **FLAC** (Vorbis comment) files are written - the rest are reported in the summary instead of being touched. The existing tag is read back first, so title, track number and every other frame are kept; only `TPE1`/`TALB` are replaced. Each file is rewritten next to itself and swapped in, so a failure half way never leaves a half written track.

### *Use relative paths* on a playlist you already have

Right-click one or more playlist files in the tree and pick **Use relative paths** to rewrite them on disk so their entries point at the music *relative to the playlist file*, exactly the spelling the app's own save produces. That is what makes an existing playlist survive being moved or copied together with its music folder - a playlist written by another program, or saved before a move, is normally full of absolute paths.

- Only the path lines change. `#EXTM3U`, `#EXTINF` headers, comments and the line endings are kept byte for byte, so titles and ordering are untouched.
- Entries that sit on another drive (or another share) have no relative form and stay absolute; the status line tells you how many. Move that music next to the playlist first if you want those converted too.
- A file that is already relative is not rewritten at all, so nothing is touched and its modification time stays put.
- Non-UTF-8 playlists are refused instead of being re-encoded, because re-encoding would corrupt every non-ASCII track name.
- `.pls` files work too: only their `FileN=` values are rewritten.

*Save as playlist* writes relative paths on its own whenever the playlist lands on the same drive as the music - this menu item is for the playlists that already exist.

## Keyboard shortcuts

| Keys | Action |
| --- | --- |
| `Ctrl+S` | Save the playlist (always asks where) |
| `Ctrl+Up` / `Ctrl+Down` | Move selected entries up / down (works with multi-selection) |
| `Delete` | Remove selected entries (no confirmation) |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / previous playlist tab (wraps around) |
| `Ctrl+F4` | Close the open playlist tab (asks to save if it has unsaved work) |
| `Enter` in the tree | Add the selection to the open playlist |
| `E` | Show the selected entry in Windows Explorer |
| `Alt+click` on a folder arrow | Collapse the folder and everything under it |
| `Right` / `Left` in the tree | Expand / collapse the selected folder |
| `Alt+Left` in the tree | Collapse the selected folder recursively |

The save dialog starts in the deepest folder that contains every track of the playlist, and writes **relative paths** (forward slashes) whenever the playlist sits on the same drive - so the folder and the playlist can be moved or copied together and keep working.

## What it reads and writes

- Playlists: `.m3u`, `.m3u8` (read and write), `.pls` (read only - *Use relative paths* rewrites only its `FileN=` values, the app never creates a `.pls`).
- Music: mp3, mp2, flac, m4a, m4b, aac, ogg, oga, opus, wav, wma, aiff, aif, ape, wv, alac, dsf, dff, mpc, spx, tta, mid, midi, mod, xm, it, s3m, vgm, vgz, nsf, spc, psf, gbs.
- Title, track number, album and artist are read from ID3v2 tags (MP3) and Vorbis comments (FLAC/OGG). Other formats fall back to the file name, e.g. `03 - Intro.flac` becomes track 3, "Intro". Artist and album can be written back into MP3 (ID3v2.3/2.4, plus ID3v1 if present) and FLAC (Vorbis comment) files - see *Generate ID3 tags from file names*.
- Track lengths are read straight out of the container headers - no decoding and no external library: MP3 (Xing/Info frame count, otherwise a constant-bitrate estimate), FLAC (STREAMINFO), WAV (RIFF fmt/data), OGG/Opus (last granule position) and M4A/MP4 (mvhd box). Formats outside that list show a dash instead of a length. Metadata, lengths and sizes are read lazily per row, so a 50 000 track playlist only pays for what is on screen.

## Build

Requires the .NET 8 SDK on Windows:

```
dotnet build src/PlaylistMaker/PlaylistMaker.csproj -c Release
dotnet run --project src/PlaylistMaker/PlaylistMaker.csproj
```

CI (GitHub Actions, `windows-latest`) builds and publishes a framework-dependent `win-x64` zip as the `PlaylistMaker-win-x64` artifact - that needs the .NET 8 Desktop Runtime, not the full SDK.

Regenerate the icon with `python tools/generate-icon.py` (needs Pillow).

## Licence

MIT.
