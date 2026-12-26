# Solaris 1.3.12 integration

These snippets target Solaris **1.3.12** (`ThemeApiVersion 2.10.0`). Apply them to a copy of the installed theme, then restart Playnite Fullscreen.

Plugin identity used by the theme:

| Key | Value |
|---|---|
| `SourceName` | `DownloadMonitor` |
| Addon `Id` (`PluginStatus`) | `DownloadMonitor_a3f8c2e1-7b94-4d6a-9c15-2e8f0b4d7a61` |

Settings root (`AddSettingsSupport`, `SettingsRoot = "Settings"`):

| Path | Meaning |
|---|---|
| `OpenDownloadsCommand` | Always-executable `ICommand` that opens All Downloads |
| `HasActive` / `HasActiveDownloads` | True while a transfer is running |
| `ActiveDownloadCount` / `ActiveCount` | Active transfer count |
| `TotalDownloadCount` | Active + queued/paused |

Optional visibility binding (same pattern Solaris already uses for SuccessStory):

```xml
Visibility="{PluginSettings Plugin=DownloadMonitor, Path=HasActive, Converter={StaticResource BooleanToVisibilityConverter}, FallbackValue=Collapsed}"
```

The plugin controls already collapse themselves when idle, so the binding is optional.

## 1. Top bar — `Views/Main.xaml`

### Primary: always-visible Downloads icon

Insert in the left TopBar button `StackPanel`, immediately after `ButtonSupportedPlugins` (around line 4075), using Solaris native `ButtonIconStyle` + `Tag="TopBar"`:

```xml
<!-- Button: Downloads (Download Monitor) -->
<ButtonEx x:Name="ButtonDownloadMonitor" Content="&#xe896;" Style="{DynamicResource ButtonIconStyle}" Tag="TopBar"
    Command="{PluginSettings Plugin=DownloadMonitor, Path=OpenDownloadsCommand}" VerticalAlignment="Center" />
```

This button stays visible when 0 downloads are active or only queued items exist. Fullscreen: D-pad Up, then A.

`GetMainMenuItems` is Desktop-only, so this command is the Fullscreen entry point.

### Optional: live progress pill

Insert after the `GameClosing` panel (after line 4143), still inside the center `StackPanel` (`Grid.Column="1"`):

```xml
<ContentControl x:Name="DownloadMonitor_TopBarIndicator" Focusable="True"/>
```

See `Main.xaml.snippet.xaml` and `Main.xaml.diff`.

The indicator is focusable while a transfer is running. Controller **A** / Enter or a mouse click opens **All Downloads**. It collapses as soon as the last active download finishes.

Note: in horizontal layout Solaris can hide `TopBar` (`TO_TopBarAlwaysVisible=False`). The icon and indicator hide with it.

## 2. Game card — `DerivedStyles/ListGameItemTemplate.xaml`

Insert inside `Grid x:Name="Content"` after the BackgroundChanger border and before `BorderDarken`:

```xml
<ContentControl x:Name="DownloadMonitor_GameCardBadge" VerticalAlignment="Bottom" IsHitTestVisible="False"/>
```

Do **not** edit `DerivedStyles/ListGameItemStyle.xaml`. Playnite injects plugin controls only into the `GameListItem` template.

The badge is a bottom scrim + pill and only appears while that game is actively transferring. At 100% / Fully Installed it disappears immediately, including when you navigate onto the card after completion.

## 3. Game details — `Views/GameDetails.xaml`

Do **not** insert the control inside the horizontal `Buttons` `StackPanel` — that row crushes it to button size.

In Solaris 1.3.12, `Grid x:Name="Info"` is line 733 and row 6 is `Height="*"`. `StackPanel x:Name="Buttons"` is line 1079. Replace `Grid.Row="6"` on `Buttons` with a vertical wrapper and place the progress card **above** `PART_ButtonContext`:

```xml
<StackPanel Grid.Row="6" Orientation="Vertical" HorizontalAlignment="Left" VerticalAlignment="Bottom">
    <ContentControl x:Name="DownloadMonitor_GameDetailsProgress" HorizontalAlignment="Left" Margin="0,0,0,12" />
    <StackPanel x:Name="Buttons" Orientation="Horizontal" HorizontalAlignment="Left" VerticalAlignment="Bottom">
        <ButtonEx x:Name="PART_ButtonContext" MaxWidth="250" Width="{Binding ActualWidth, ElementName=TimePlayed}" Margin="0,0,10,0" Tag="Alt" />
        <!-- original Buttons children stay here -->
    </StackPanel>
</StackPanel>
```

The inner `Buttons` panel no longer owns `Grid.Row="6"`. Row 6 is the leftover `*` row of `Info` and does not clip the card. Playnite injects the control because `GameDetails.OnApplyTemplate` calls `InitializePluginControls` and `GetGameViewControl` receives `args.Name = "GameDetailsProgress"`. The details card collapses as soon as the download completes.

## 4. Optional MainMenu button

For themes that override MainMenu's button stack:

```xml
<ButtonEx Content="Downloads"
    Command="{PluginSettings Plugin=DownloadMonitor, Path=OpenDownloadsCommand}" />
```

## 5. Optional standalone queue

```xml
<ContentControl x:Name="DownloadMonitor_Queue"/>
```

Shows **Active** and **Queued / Paused**. The Fullscreen overlay opened from the top bar icon is the controller-first path.

## Other themes

Add the same `ContentControl` names. `SourceName` must stay `DownloadMonitor`. Each placeholder receives a new control instance from `GetGameViewControl`.
