# Solaris 1.3.12 integration

These snippets target Solaris **1.3.12** (`ThemeApiVersion 2.10.0`). Apply them to a copy of the installed theme, then restart Playnite Fullscreen.

Plugin identity used by the theme:

| Key | Value |
|---|---|
| `SourceName` | `DownloadMonitor` |
| Addon `Id` (`PluginStatus`) | `DownloadMonitor_a3f8c2e1-7b94-4d6a-9c15-2e8f0b4d7a61` |

Optional visibility binding (same pattern Solaris already uses for SuccessStory):

```xml
Visibility="{PluginSettings Plugin=DownloadMonitor, Path=HasActive, Converter={StaticResource BooleanToVisibilityConverter}, FallbackValue=Collapsed}"
```

The plugin controls already collapse themselves when idle, so the binding is optional.

## 1. Top bar — `Views/Main.xaml`

Insert after the `GameClosing` panel (after line 4143), still inside the center `StackPanel` (`Grid.Column="1"`):

```xml
<ContentControl x:Name="DownloadMonitor_TopBarIndicator" Focusable="False"/>
```

See `Main.xaml.snippet.xaml` and `Main.xaml.diff`.

Note: in horizontal layout Solaris can hide `TopBar` (`TO_TopBarAlwaysVisible=False`). The indicator hides with it. Moving the control outside `TopBar` is a theme-author decision.

Clicking the indicator toggles the in-control queue. `DownloadMonitor_Queue` can also be placed anywhere as a standalone list.

## 2. Game card — `DerivedStyles/ListGameItemTemplate.xaml`

Insert inside `Grid x:Name="Content"` after the BackgroundChanger border and before `BorderDarken`:

```xml
<ContentControl x:Name="DownloadMonitor_GameCardBadge" VerticalAlignment="Bottom" IsHitTestVisible="False"/>
```

Do **not** edit `DerivedStyles/ListGameItemStyle.xaml`. Playnite injects plugin controls only into the `GameListItem` template.

The badge sits under the cover decorations and may overlap the title / Now Playing strip from `ListGameItemStyle`. Check this visually on Windows.

## 3. Game details — `Views/GameDetails.xaml`

Insert inside `StackPanel x:Name="Buttons"` immediately after `PART_ButtonContext`:

```xml
<ContentControl x:Name="DownloadMonitor_GameDetailsProgress"/>
```

The same control name also works in the horizontal details panel of `Views/Main.xaml` if you want progress there too.

## Other themes

Add the same `ContentControl` names. `SourceName` must stay `DownloadMonitor`. Each placeholder receives a new control instance from `GetGameViewControl`.
