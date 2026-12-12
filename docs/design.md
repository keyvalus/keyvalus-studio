# Keyvalus Studio design guide

How the app looks and the rules new views and dialogs follow. The styles live in
`KeyvalusStudio.App/Themes/Colors.axaml` (colors and sizes per theme) and `Themes/Controls.axaml`
(control styles); use them through `DynamicResource` so a theme switch recolors open windows.

## Colors

The palette is Visual Studio 2026's, from Microsoft's
[theme color token reference](https://learn.microsoft.com/visualstudio/extensibility/ux-guidelines/theme-color-token-reference)
(translucent tokens flattened over the surface they sit on), plus values sampled from Visual Studio
where the reference has no token (tool bars, editor borders). The accent and the panel borders are
the app's own. `Colors.axaml`'s header lists which token each key uses.

| | Light | Dark |
|---|---|---|
| Window, menu bar, tool bar area, dialogs (`ShellBackground`) | `#EEEEEE` | `#1C1C1C` |
| Tool windows, panes, grids, tree, Output and console (`PanelBackground`) | `#F9F9F9` | `#282828` |
| Editor background, the same on hover and focus (`EditorBackground`) | `#FDFDFD` | `#2C2C2C` |
| Editor border / its bottom row while editable | `#EEEEEE` / `#DBDBDB` | `#303030` / `#353535` |
| Read-only editor | `#F9F9F9` | `#282828` |
| Disabled editor (window color, plain border) / disabled text | `#EEEEEE` / `#9F9F9F` | `#1C1C1C` / `#767676` |
| Accent: focus line, selection bar, focused button border, selected tab | `#007F52` | `#14A06C` |
| Panel and document borders (`PanelBorder`) | `#D0D0D0` | `#404040` |
| Section, footer and grid lines | `#E5E5E5` | `#3A3A3A` |
| Selected row (trees, grids, lists, wizard steps) | `#EAEAEA` | `#353535` |
| Hovered tool bar button | `#E8E8E8` | `#333333` |
| Menus and drop-downs / hovered item | `#F9F9F9` / `#EAEAEA` | `#2C2C2C` / `#383838` |
| Tool bar: panel / outline / grip / separator | `#F7F7F7` / `#E0E0E0` / `#E8E8E8` / `#E4E4E4` | `#262626` / `#0E0E0E` / `#131313` / `#383838` |
| Status bar / its text and Ready icon | `#EEEEEE` / black | `#131313` / white |
| Secondary text (hints, shortcuts) | `#5E5E5E` | `#9D9D9D` |
| About / Updater title | `#EF6565` | `#EF6565` |

Selected text is `#C2E9D3` with dark text (light) and `#1F5C41` with white text (dark).

## Icons

`KeyvalusStudio.App/Assets/Icons/*.svg`: 16×16. Straight edges sit on whole pixels so they stay sharp;
curves and diagonals (circles, arrows, chevrons, the X of Delete and Clear) are true vector shapes,
never pixel steps, which look like a chain of dots and turn ragged at 125 % / 150 % display scaling.
Colors only through the classes `Black`, `White`, `Blue`, `Red`, `Yellow`, `Green`, which
`ThemeIconPalette` / `ThemeDisabledIconPalette` recolor per theme and for disabled buttons; `ThemeSubtleIconPalette` draws an icon in one gray beside
subtle text (the Start Window's bottom links; `Help.svg`'s `Disc` class turns its disc into a ring there). Code gets a
path with `Icons.Get("Name")`; XAML uses `/Assets/Icons/Name.svg`. Never write the assembly name into
a resource path (the exe is `Keyvalus`).

## Text

- Main font Segoe UI 9 pt (12 px) everywhere (`AppFontFamily`, `AppFontSize`).
- Options > Fonts sets the Text Editor font (values, console: `EditorFontFamily` / `EditorFontSize`)
  and the Server Explorer font; both apply at once.
- US English in all UI text.

## Layout rules

- **Labels above editors**, never to their left. A label (16 px TextBlock) sits exactly **4 px** above
  its editor in every view and dialog (see Forms below); on Canvas pages the editor is 20 px below its
  label.
- **Editors** (TextBox, ComboBox, editable ComboBox, NumericUpDown) look alike in every state: 26 px
  high, 4 px corners, text 6 px in and centered; a slightly darker bottom row while editable, a
  stronger border on hover, 2 green bottom rows on focus, a plain border when read-only or disabled. The
  background never changes on hover or focus. Numbers are right-aligned with small stacked chevrons
  inside the box. A combo inside a grid cell (`ComboBox.inline`) draws no box at all.
- **Corners**: one radius, `ControlCornerRadius` (4 px, Windows 11's), for editors, buttons, trees,
  lists, grids, group boxes and bordered panes (`Border.rounded`). The main window's big areas, the
  Server Explorer and Output panels (`Border.toolPanel`) and the document area, use 8 px (as Visual
  Studio's tool windows do). The content is clipped to the inside of the border
  (`u:InnerClip.IsEnabled`, which the shared styles set), not with `ClipToBounds`: that clips to the
  outer edge, so the content still paints over the line where the corners curve.
- **Selection**: the selected row is a gray fill (inset 4 px with rounded corners in trees and the
  wizards' steps) with a 3×14 px accent bar at its left; grids put that bar on the current cell, and
  combo drop-downs on the selected item. Nothing changes color on hover in trees.
- **Buttons**: `Button.dialog` in dialog footers (text only), `Button.cmd` in documents (icon + text),
  `Button.tb` in tool bars (icon only). The icon and text are centered as drawn.
- **Section headers** (`c:SectionHeader`): bold caption with a line to the right edge, on the same
  reaching 2 px past the fields under it on both sides (see Forms).
- **Pane headers** (key document's Key / Value panes, Pub/Sub's group boxes): 28 px, 6 px in, a line
  under them, the caption centered (9 px above and below the capitals).
- **Trees**: 8 px from the expand arrow to the node icon, 20 px per level (`TreeItemSpacing`,
  `TreeViewItemIndent`).
- **Menus**: drop-down and context-menu items highlight as a rounded box 4 px in from the sides, 22 px
  high; the menu bar's items have 8 px at each side and a 25 px high highlight. Separators start
  where the item text does: past the icon column, or 8 px in for a context menu with no icons
  (`ContextMenu.noIcons`).
- **Check boxes and radio buttons**: 16 px; checked radio is a green disc with a 10 px white dot.
- **Scroll bars** (Windows 11 style, every ScrollViewer and grid): 16 px (`ScrollBarSize`), always
  shown in their own space, never over the content, with a faint track. At rest the thumb is a 2 px
  line; with the pointer on the bar (or while dragging) it grows to 6 px with round ends and 8×4 px
  filled arrows appear, lighter on hover. No thumb when there is nothing to scroll.

## Forms

Every dialog, tab page, wizard page and Options page uses the same sizes. They are set once in
`Themes/Controls.axaml` ("Form layout"); views use the classes and never set their own margins for
these gaps.

| | Size | How |
|---|---|---|
| Content padding | 12 px to the fields, 10 px to headers and lines | dialog edge (`c:DialogLayout`), tab page border (`TabControl.classic`: 10 px above the first header, 12 px elsewhere) |
| Headers and lines | 2 px past the content | section headers and separator lines (dialog header and footer lines, Stream Trim's) reach 2 px out on both sides: labels, editors, check boxes, radio buttons and buttons under them sit 2 px inside the caption and line (check box and radio glyphs are drawn flush left) |
| Label to editor | 4 px | `StackPanel.form` / `Grid.form` (spacing 4) |
| Field to next field | 12 px | the label or group that starts the next field has the `next` class |
| Section header | 16 px above, 8 px below, 2 px out on each side | `c:SectionHeader` in a form panel (its margin reaches out); the first in its panel sits at the top |
| Section shown or hidden as one | 16 px above | `StackPanel.section` (header + fields), e.g. SSL / SSH settings |
| Two columns | 12 px apart | `Grid.form` (`ColumnSpacing` 12), `ColumnDefinitions="*,*"` or `*,88` |
| Option list | 6 px between items | `StackPanel.options` (radio buttons, check boxes) |
| Sub-option | 21 px in | `indent` class: under the caption of the option it belongs to |
| Editors | 26 px high | TextBox, ComboBox, NumericUpDown (see Layout rules) |
| Wizard page | 18 px from the steps, level with their top, 2 px inside the lines | `c:WizardLayout` |

A typical form:

```xml
<StackPanel Classes="form">
    <c:SectionHeader Text="Timeouts" />
    <Grid Classes="form" ColumnDefinitions="*,*" RowDefinitions="Auto,Auto">
        <TextBlock Text="Connection Timeout (sec):" />
        <NumericUpDown Grid.Row="1" ... />
        <TextBlock Grid.Column="1" Text="Execution Timeout (sec):" />
        <NumericUpDown Grid.Row="1" Grid.Column="1" ... />
    </Grid>
    <TextBlock Classes="next" Text="Discovery Limit:" />
    <NumericUpDown ... />
    <c:SectionHeader Text="Safety" />
    <CheckBox Content="Read-only" />
</StackPanel>
```

`next`, `indent` and `section` each set the control's Margin: give a control only one of them, and no
Margin of its own. Absolute (Canvas) layouts (About, Updater, Import and Export Settings, the Options
Categories page) keep the same edges by hand: headers and lines at 10 px, the content at 12 px.

## Dialogs

Every dialog is a `c:DialogWindow` with a `c:DialogLayout` and a `DialogViewModel`:

- A 30 px title row drawn by the window: caption at the left, only the close button (About and
  Updater show no caption). Centered on the window that opened it.
- Header: "Connection: / Database:" rows, then a line; the dialog's fields; an error line; a line and
  the OK / Cancel buttons at the bottom right (extra footer content, such as Test Connection, at the
  left). A busy dialog shows an 80 px progress bar left of OK.
- Width 446 unless the dialog sets its own. Height fits the content, never below `MinHeight`; the
  window's own MinHeight stays 0 (Windows would count the title bar in it).
- Message boxes: icon and text centered on each other, buttons at the bottom right, at least 320 px wide.

| Dialog | Size |
|---|---|
| About | 534×306 |
| Updater | 534×224 |
| Import/Export Settings | 476×394 |
| License | 619×692 |
| Connection | 453×456 |
| New Key | 554×674 |
| New Row | 554×562 |
| Export / Import Keys | 548×557 |
| Set TTL | 446×250 (min) |
| Stream Group | 446×240 (min) |
| Stream Trim | 446×311 |
| Copy Database | 446×366 (min) |
| Filter | 446×312 (min) |
| Config Property | 446×231 (min) |
| Rename Key, Delete Keys | 446×192 (min) |
| Backup | 446×159 (min) |
| Stream Groups | 820×680, resizable, no Maximize |
| Customize (tool bars) | 600×460 |
| Choose Color | 304×412 (the picker at 80 %, 12 px each side) |

## Main window

- Menu in the title bar, on the tool bar area's color.
- Tool bars Standard, Server and Database (`Controls/ToolStrip`), in Visual Studio 2026's style: each
  a 30 px rounded panel with a 1 px outline, 4 px apart, a thin darker strip on its left as the grip
  (accent on hover) and a **...** button on its right. The grip drags a tool bar before or after
  another; **...** → Add or Remove Buttons (the list stays open), Reset Toolbar, Customize...;
  right-click or View > Toolbars hides whole tool bars. `Utils/ToolbarLayout` keeps hidden tool bars,
  hidden buttons and the order in `Settings.MainWindow`. A button's name and shortcut come from its
  tool tip ("Cut (Ctrl+X)"). Separators show only between visible buttons.
- Server Explorer on the left (its first connection selected at startup); 26 px document tabs joined
  to the bordered document area, their top line level with Server Explorer's, × only on the active
  tab, the connection's category shape after the icon.
- Bottom panel: Output, and each connection's Console as a tab next to it.
- Status bar: a solid bar with the status text and the Ready icon in the text color.
- Reopens where and as big as it was closed (`Settings.MainWindow`); a place on a screen that is gone
  falls back to centering.
