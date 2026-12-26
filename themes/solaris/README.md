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
<ContentControl x:Name="DownloadMonitor_TopBarIndicator" Focusable="True"/>
```

See `Main.xaml.snippet.xaml` and `Main.xaml.diff`.

The indicator is focusable. Controller **A** / Enter or a mouse click opens the **All Downloads** overlay. The same panel is available from Playnite's main menu as **Downloads**.

Note: in horizontal layout Solaris can hide `TopBar` (`TO_TopBarAlwaysVisible=False`). The indicator hides with it. Use the main menu entry if the top bar is hidden.

## 2. Game card — `DerivedStyles/ListGameItemTemplate.xaml`

Insert inside `Grid x:Name="Content"` after the BackgroundChanger border and before `BorderDarken`:

```xml
<ContentControl x:Name="DownloadMonitor_GameCardBadge" VerticalAlignment="Bottom" IsHitTestVisible="False"/>
```

Do **not** edit `DerivedStyles/ListGameItemStyle.xaml`. Playnite injects plugin controls only into the `GameListItem` template.

The badge is a bottom scrim + pill and only appears while that game is actively transferring.

## 3. Game details — `Views/GameDetails.xaml`

Do **not** insert the control inside the horizontal `Buttons` `StackPanel` — that row crushes it to button size.

In `Grid.Row="6"`, wrap the original buttons in a vertical stack and place the progress card **above** them:

```xml
<StackPanel Grid.Row="6" Orientation="Vertical" HorizontalAlignment="Left" VerticalAlignment="Bottom">
    <ContentControl x:Name="DownloadMonitor_GameDetailsProgress" Margin="0,0,0,12" />
    <StackPanel x:Name="Buttons" Orientation="Horizontal" HorizontalAlignment="Left" VerticalAlignment="Bottom">
        <ButtonEx x:Name="PART_ButtonContext" MaxWidth="250" Width="{Binding ActualWidth, ElementName=TimePlayed}" Margin="0,0,10,0" Tag="Alt" />
        <!-- original Buttons children stay here -->
    </StackPanel>
</StackPanel>
```

The inner `Buttons` panel no longer owns `Grid.Row="6"`. The details card collapses as soon as the download completes.

## 4. Optional standalone queue

```xml
<ContentControl x:Name="DownloadMonitor_Queue"/>
```

Shows **Active** and **Queued / Paused**. The Fullscreen overlay opened from the top bar is the controller-first path.

## Other themes

Add the same `ContentControl` names. `SourceName` must stay `DownloadMonitor`. Each placeholder receives a new control instance from `GetGameViewControl`.
