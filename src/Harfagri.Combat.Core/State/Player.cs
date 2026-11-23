namespace Harfagri.Combat.Core.State
{
    public enum Player : byte
    {
        A = 0,
        B = 1,
    }

    public static class PlayerExtensions
    {
        public static Player Other(this Player p) => p == Player.A ? Player.B : Player.A;
    }
}
