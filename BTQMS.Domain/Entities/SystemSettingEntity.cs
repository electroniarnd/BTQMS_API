namespace BTQMS.Domain.Entities;

// ── SystemSetting Entity ──────────────────────────────────────────────────────
public class SystemSetting
{
    public string  SettingKey   { get; private set; } = "";
    public string? SettingValue { get; private set; }
    public DateTime UpdatedAt   { get; private set; } = DateTime.UtcNow;
    public int?    UpdatedBy    { get; private set; }

    public static SystemSetting Create(string key, string? value, int? updatedBy = null) =>
        new()
        {
            SettingKey   = key,
            SettingValue = value,
            UpdatedAt    = DateTime.UtcNow,
            UpdatedBy    = updatedBy
        };

    public void Update(string? value, int updatedBy)
    {
        SettingValue = value;
        UpdatedAt    = DateTime.UtcNow;
        UpdatedBy    = updatedBy;
    }
}
