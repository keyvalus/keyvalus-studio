[Docs](README.md) / App

# Settings & Themes

Options, fonts, categories, light and dark themes.

Open <kbd>Tools</kbd> → <kbd>Options...</kbd>. Settings are grouped by area, and the search box finds any option by name.

![Tools, Options: the General page](images/settings.png)

## General

| Option | Meaning |
|---|---|
| Theme | Light, Dark, or follow the system setting. |
| Start window | What to show when the app starts. The Start Window's **Show this page at startup** check box sets the same option. |
| Load keys page size | How many keys Server Explorer loads at a time. |
| Delete keys page size | How many keys are deleted per batch when deleting by pattern. |
| Output max lines | How many lines the Output window keeps. |
| Monitor refresh interval | Seconds between monitor updates. |

## Themes

Switch quickly from <kbd>Tools</kbd> → <kbd>Theme</kbd>: **Light**, **Dark**, or **Use system settings** to follow the system's light or dark mode. The whole app changes, including the console and editors.

## Toolbars

Each toolbar has a grip (the thin strip along its left edge) and a **...** button on its right.

- Drag a toolbar by its grip to put it before or after another one.
- Click **...** → **Add or Remove Buttons** to pick the buttons it shows. The list stays open, so you can change several at once. **Reset Toolbar** brings back all its buttons.
- Right-click the toolbar area, or open <kbd>View</kbd> → <kbd>Toolbars</kbd>, to hide or show whole toolbars.
- **Customize...** (in both menus) lists every toolbar and its buttons in one dialog.

Keyvalus Studio remembers your toolbars the next time it starts.

## Window layout

Server Explorer and the Output panel (Output and the Consoles, in tabs) are tool panels. Each docks on a side of the main window:

- **Server Explorer** docks on the left (the default) or the right of the main window.
- **Output** docks below (the default), above, left or right of the documents.

To change a panel:

- **Move it.** Right-click the panel's caption and choose a side under **Position**. The same sides are in <kbd>Window</kbd> → <kbd>Server Explorer</kbd> and <kbd>Window</kbd> → <kbd>Output and Consoles</kbd>.
- **Resize it** by dragging the splitter between the panel and the documents.
- **Hide it** with **Hide** on the caption's right-click menu. Server Explorer's close button hides it too. Output's close button closes the tab in front, and the panel hides with its last tab. Hiding the Output panel keeps your consoles open. <kbd>View</kbd> → <kbd>Server Explorer</kbd> (<kbd>Ctrl</kbd>+<kbd>W</kbd>) and <kbd>View</kbd> → <kbd>Output</kbd> (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>O</kbd>) show them again. Opening a console shows the Output panel too.

![Server Explorer docked on the right of the main window, with the Output panel below the documents](images/window-layout.png)

Keyvalus Studio remembers each panel's side and size.

## Fonts

Choose the font and size for Server Explorer and for the value editors under <kbd>Environment</kbd> → <kbd>Fonts</kbd>. Changes apply straight away.

## Categories

Under <kbd>Environment</kbd> → <kbd>Categories</kbd>, add categories and give each a name, color and shape. Open tabs update straight away when you change them. See [Connections](connections.md#categories).

## Product updates

Under <kbd>Environment</kbd> → <kbd>Product Update</kbd>, choose whether Keyvalus Studio checks for a new version when it starts. See [Security & Updates](security.md#updates).

## Defaults for new connections

The <kbd>Server Explorer</kbd> and <kbd>Connection</kbd> sections hold the defaults used for new connections: timeouts, the default key filter, namespace separators, how databases are named and how many are discovered, and how key names are shown inside folders.

---

[← Previous: Monitoring & Admin](monitoring.md) · [Next: Security & Updates →](security.md)
