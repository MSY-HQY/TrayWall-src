# Theme Color Palette Reference

## User's Named Themes

### Light (科技白)
- Bg: `#FAFAF7`
- Hover: `#EFEFE8`
- Line: `#E2E2DA`
- Text: `#1C1C1C` (ARGB 255,28,28,28)
- Dim: `#A09A9C` (ARGB 255,160,160,156)

### Dark (暗夜灰)
- Bg: `#1F1F1F`
- Hover: `#2A2A2A`
- Line: `#3A3A3A`
- Text: `#E6E6E6` (ARGB 255,230,230,230)
- Dim: `#6E6E6A` (ARGB 255,110,110,106)

## Implementation Pattern

```csharp
static class Theme
{
    public static string Mode = "light"; // light / dark / system
    public static Color Bg    => Mode == "dark" ? DarkBg    : LightBg;
    public static Color Hover => Mode == "dark" ? DarkHover : LightHover;
    public static Color Line  => Mode == "dark" ? DarkLine  : LightLine;
    public static Color Text  => Mode == "dark" ? DarkText  : LightText;
    public static Color Dim   => Mode == "dark" ? DarkDim   : LightDim;
    // ... static readonly Color LightBg = ..., DarkBg = ...
}
```

- **Apply everywhere**: `PopupMenu`, `ColorPicker`, `IntervalDialog`, any custom form.
- **Switch**: `Theme.Mode = newMode; BuildMenu();` — next `ShowAt` picks up new colors.
- **Config key**: `theme=light|dark|system`, read/write in `AppConfig`.
- **On init**: `Theme.Mode = cfg.Theme;` in `TrayApp` constructor.
