using global::System;

namespace Workflow_Timer.Models
{
    // Persisted RGB colors use #RRGGBB (opaque; separate from widget opacity).
    public sealed class CustomThemeColors
    {
        public string LeftBackground { get; set; } = "#20352F";
        public string LeftForeground { get; set; } = "#F1F1F1";
        public string CenterBackground { get; set; } = "#222C3C";
        public string CenterForeground { get; set; } = "#F1F1F1";
        public string RightBackground { get; set; } = "#302B40";
        public string RightForeground { get; set; } = "#F1F1F1";
        public string SecondaryText { get; set; } = "#B9B9B9";
        public string SurfaceBackground { get; set; } = "#283346";
        public string Accent { get; set; } = "#3573B9";
        public string SettingsBackground { get; set; } = "#171D27";
        public string PrimaryButtonText { get; set; } = "#FFFFFF";
        public string SecondaryButtonBackground { get; set; } = "#343B4B";
        public string SecondaryButtonText { get; set; } = "#FFFFFF";
        public string InputBackground { get; set; } = "#283346";
        public string InputText { get; set; } = "#F1F1F1";
        public string SettingsForeground { get; set; } = "#F1F1F1";
        // Semantic colors remain independent of primary/secondary button styling.
        public string WarningText { get; set; } = "#FFC46B";
        public string DestructiveButtonBackground { get; set; } = "#A23849";
        public string DestructiveButtonText { get; set; } = "#FFFFFF";
        public string MainBackground { get; set; } = "#171D27";

        public CustomThemeColors Copy() => (CustomThemeColors)MemberwiseClone();
    }
}
