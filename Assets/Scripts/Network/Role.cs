namespace NTT.Network
{
    public enum Role
    {
        Experiencer,
        Performer,
    }

    public static class RoleExtensions
    {
        // 跟 docs/02_通訊協定.md 的 role 字串完全對應，不可單方面修改。
        public const string ExperiencerWireValue = "experiencer";
        public const string PerformerWireValue = "performer";

        public static string ToWireString(this Role role) =>
            role == Role.Experiencer ? ExperiencerWireValue : PerformerWireValue;

        public static bool TryParse(string value, out Role role)
        {
            switch (value)
            {
                case ExperiencerWireValue:
                    role = Role.Experiencer;
                    return true;
                case PerformerWireValue:
                    role = Role.Performer;
                    return true;
                default:
                    role = default;
                    return false;
            }
        }
    }
}
