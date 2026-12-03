using ActionEffectRange.Actions.Data;
using Sheets = Lumina.Excel.Sheets;

namespace ActionEffectRange.UI
{
    public static class ActionDataInterfacing
    {
        // Name with class/job and PvP tags, without the id; role actions
        // (no single class/job) show their class/job category instead
        public static string GetActionLabel(Sheets.Action row)
        {
            var classjobRow = row.ClassJob.ValueNullable;
            var category = row.ClassJobCategory.RowId > 1
                ? row.ClassJobCategory.ValueNullable?.Name.ExtractText() : null;
            var classjob = classjobRow != null && classjobRow.Value.RowId > 0
                ? $" [{classjobRow.Value.Abbreviation.ExtractText()}]"
                : !string.IsNullOrEmpty(category) ? $" [{category}]" : string.Empty;
            var pvp = row.IsPvP ? " [PvP]" : string.Empty;
            return $"{row.Name.ExtractText()}{classjob}{pvp}";
        }

        public static float DegToCycle(float deg) => deg / 360;
        
        public static float CycleToDeg(float cycle) => cycle * 360;

        public static float DegToRad(float deg)
            => MathF.PI * deg / 180;

        public static float RadToDeg(float rad)
            => 180 * rad / MathF.PI;
    }
}
