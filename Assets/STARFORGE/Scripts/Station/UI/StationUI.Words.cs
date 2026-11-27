namespace Starforge
{
    public partial class StationUI
    {
        /// <summary>"год", "года" or "лет" after a number of years.</summary>
        public static string YearsWord(int n)
        {
            int m = n % 100, d = n % 10;
            if (m >= 11 && m <= 14) return "лет";
            return d == 1 ? "год" : d >= 2 && d <= 4 ? "года" : "лет";
        }
    }
}
