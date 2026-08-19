using System;

namespace Dugout.Core
{
    /// <summary>
    /// A calendar day stored as a single int (days since 1 Jan 2000). Careers run for decades and
    /// the world simulation touches dates constantly, so this stays a 4-byte value type rather
    /// than a DateTime — comparison and arithmetic are single instructions and it serialises flat.
    /// </summary>
    public struct GameDate : IEquatable<GameDate>, IComparable<GameDate>
    {
        public const int EpochYear = 2000;

        /// <summary>Days since 1 January 2000.</summary>
        public int Day;

        public GameDate(int dayNumber)
        {
            Day = dayNumber;
        }

        private static readonly int[] DaysInMonthCommon = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };

        private static readonly string[] MonthNames =
        {
            "January", "February", "March", "April", "May", "June",
            "July", "August", "September", "October", "November", "December"
        };

        private static readonly string[] MonthShort =
        {
            "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"
        };

        private static readonly string[] DayNames =
        {
            "Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"
        };

        public static bool IsLeapYear(int year)
        {
            return (year % 4 == 0 && year % 100 != 0) || year % 400 == 0;
        }

        public static int DaysInYear(int year)
        {
            return IsLeapYear(year) ? 366 : 365;
        }

        public static int DaysInMonth(int year, int month)
        {
            if (month == 2 && IsLeapYear(year)) return 29;
            return DaysInMonthCommon[month - 1];
        }

        public static GameDate FromYmd(int year, int month, int day)
        {
            int total = 0;
            for (int y = EpochYear; y < year; y++) total += DaysInYear(y);
            for (int m = 1; m < month; m++) total += DaysInMonth(year, m);
            total += day - 1;
            return new GameDate(total);
        }

        public void ToYmd(out int year, out int month, out int day)
        {
            int remaining = Day;
            int y = EpochYear;
            while (true)
            {
                int len = DaysInYear(y);
                if (remaining < len) break;
                remaining -= len;
                y++;
            }

            int m = 1;
            while (true)
            {
                int len = DaysInMonth(y, m);
                if (remaining < len) break;
                remaining -= len;
                m++;
            }

            year = y;
            month = m;
            day = remaining + 1;
        }

        public int Year
        {
            get { int y, m, d; ToYmd(out y, out m, out d); return y; }
        }

        public int Month
        {
            get { int y, m, d; ToYmd(out y, out m, out d); return m; }
        }

        public int DayOfMonth
        {
            get { int y, m, d; ToYmd(out y, out m, out d); return d; }
        }

        /// <summary>1 Jan 2000 was a Saturday, which anchors index 0 of <see cref="DayNames"/>.</summary>
        public int DayOfWeek
        {
            get { return ((Day % 7) + 7) % 7; }
        }

        public string DayName
        {
            get { return DayNames[DayOfWeek]; }
        }

        /// <summary>
        /// Football seasons straddle the new year in most of the world. A season is labelled by the
        /// year it kicked off in, and we roll over at the start of July.
        /// </summary>
        public int SeasonStartYear
        {
            get
            {
                int y, m, d;
                ToYmd(out y, out m, out d);
                return m >= 7 ? y : y - 1;
            }
        }

        public GameDate AddDays(int days) { return new GameDate(Day + days); }
        public GameDate AddWeeks(int weeks) { return new GameDate(Day + weeks * 7); }

        public GameDate AddMonths(int months)
        {
            int y, m, d;
            ToYmd(out y, out m, out d);
            int total = (y * 12 + (m - 1)) + months;
            int ny = total / 12;
            int nm = total % 12 + 1;
            int nd = MathX.Min(d, DaysInMonth(ny, nm));
            return FromYmd(ny, nm, nd);
        }

        public GameDate AddYears(int years)
        {
            int y, m, d;
            ToYmd(out y, out m, out d);
            int ny = y + years;
            int nd = MathX.Min(d, DaysInMonth(ny, m));
            return FromYmd(ny, m, nd);
        }

        /// <summary>Whole years between two dates, i.e. an age in the way a person would say it.</summary>
        public static int YearsBetween(GameDate from, GameDate to)
        {
            int fy, fm, fd, ty, tm, td;
            from.ToYmd(out fy, out fm, out fd);
            to.ToYmd(out ty, out tm, out td);
            int years = ty - fy;
            if (tm < fm || (tm == fm && td < fd)) years--;
            return years;
        }

        public static int DaysBetween(GameDate from, GameDate to)
        {
            return to.Day - from.Day;
        }

        public string ToShortString()
        {
            int y, m, d;
            ToYmd(out y, out m, out d);
            return d + " " + MonthShort[m - 1] + " " + y;
        }

        public string ToLongString()
        {
            int y, m, d;
            ToYmd(out y, out m, out d);
            return DayName + " " + d + " " + MonthNames[m - 1] + " " + y;
        }

        public string ToDayMonthString()
        {
            int y, m, d;
            ToYmd(out y, out m, out d);
            return d + " " + MonthShort[m - 1];
        }

        public override string ToString() { return ToShortString(); }

        public bool Equals(GameDate other) { return Day == other.Day; }
        public override bool Equals(object obj) { return obj is GameDate && Equals((GameDate)obj); }
        public override int GetHashCode() { return Day; }
        public int CompareTo(GameDate other) { return Day.CompareTo(other.Day); }

        public static bool operator <(GameDate a, GameDate b) { return a.Day < b.Day; }
        public static bool operator >(GameDate a, GameDate b) { return a.Day > b.Day; }
        public static bool operator <=(GameDate a, GameDate b) { return a.Day <= b.Day; }
        public static bool operator >=(GameDate a, GameDate b) { return a.Day >= b.Day; }
        public static bool operator ==(GameDate a, GameDate b) { return a.Day == b.Day; }
        public static bool operator !=(GameDate a, GameDate b) { return a.Day != b.Day; }
    }
}
