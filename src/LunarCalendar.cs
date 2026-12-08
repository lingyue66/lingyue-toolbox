using System;
using System.Collections.Generic;

namespace DnsKeeper
{
    /// <summary>
    /// 公历 ↔ 农历转换、干支、生肖、节日。算法与数据表来自 jjonline/calendar.js（MIT）。
    /// </summary>
    internal static class LunarCalendar
    {
        private const int MinYear = 1900;
        private static readonly int MaxYear = 1900 + LunarCalendarData.LunarInfo.Length - 1;

        private static readonly string[] Gan = { "甲", "乙", "丙", "丁", "戊", "己", "庚", "辛", "壬", "癸" };
        private static readonly string[] Zhi = { "子", "丑", "寅", "卯", "辰", "巳", "午", "未", "申", "酉", "戌", "亥" };
        private static readonly string[] Animals = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
        private static readonly string[] MonthNames =
            { "正", "二", "三", "四", "五", "六", "七", "八", "九", "十", "冬", "腊" };
        private static readonly string[] DayNames =
            { "初一", "初二", "初三", "初四", "初五", "初六", "初七", "初八", "初九", "初十",
              "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十",
              "廿一", "廿二", "廿三", "廿四", "廿五", "廿六", "廿七", "廿八", "廿九", "三十" };

        /// <summary>农历某年总天数。</summary>
        public static int YearDays(int year)
        {
            int sum = 348;
            for (int i = 0x8000; i > 0x8; i >>= 1)
            {
                if ((LunarCalendarData.LunarInfo[year - MinYear] & i) != 0) sum++;
            }
            return sum + LeapDays(year);
        }

        public static int LeapMonth(int year)
        {
            return (int)(LunarCalendarData.LunarInfo[year - MinYear] & 0xf);
        }

        public static int LeapDays(int year)
        {
            if (LeapMonth(year) == 0) return 0;
            return (LunarCalendarData.LunarInfo[year - MinYear] & 0x10000) != 0 ? 30 : 29;
        }

        public static int MonthDays(int year, int month)
        {
            return (LunarCalendarData.LunarInfo[year - MinYear] & (0x10000 >> month)) != 0 ? 30 : 29;
        }

        /// <summary>农历年正月初一对应的公历日期（矩阵位段最后 4 位 + 偏移）。</summary>
        public static DateTime SpringDay(int year)
        {
            uint info = LunarCalendarData.LunarInfo[year - MinYear];
            int day = (int)(info & 0x3F);
            // 基础表用低 6 位（1900-2100），扩展表同构
            if (day < 1 || day > 31) day = 31;
            return new DateTime(year, 1, day);
        }

        public class LunarDate
        {
            public int Year;
            public int Month;
            public bool IsLeapMonth;
            public int Day;
        }

        /// <summary>公历 → 农历。</summary>
        public static LunarDate SolarToLunar(DateTime solar)
        {
            long offset = (long)(solar.Date - new DateTime(1900, 1, 31)).TotalDays;
            int y = 1900;
            while (y < MaxYear && offset > 0)
            {
                offset -= YearDays(y);
                y++;
            }
            if (offset < 0)
            {
                offset += YearDays(y - 1);
                y--;
            }

            int leap = LeapMonth(y);
            bool isLeap = false;
            int m = 1, temp = 0;

            while (m <= 13 && offset > 0)
            {
                if (leap > 0 && m == leap + 1 && !isLeap)
                {
                    m--;
                    isLeap = true;
                    temp = LeapDays(y);
                }
                else
                {
                    temp = MonthDays(y, m);
                }
                if (isLeap && m == leap + 1) isLeap = false;
                offset -= temp;
                m++;
            }

            if (offset == 0 && leap > 0 && m == leap + 1)
            {
                if (isLeap) isLeap = false;
                else { isLeap = true; m--; }
            }
            if (offset < 0)
            {
                offset += temp;
                m--;
            }

            var ld = new LunarDate();
            ld.Year = y;
            ld.Month = m;
            ld.IsLeapMonth = isLeap;
            ld.Day = (int)offset + 1;
            return ld;
        }

        /// <summary>农历日序 → 显示文本（正月初一 / 冬月廿三 / 闰四月初八）。</summary>
        public static string DayText(LunarDate d)
        {
            string mon = (d.IsLeapMonth ? "闰" : "") + MonthNames[d.Month - 1] + "月";
            if (d.Day == 1) return mon;
            return DayNames[d.Day - 1];
        }

        /// <summary>日历格里通常只显示日序（初一/十五等）。</summary>
        public static string ShortDayText(int day)
        {
            return DayNames[day - 1];
        }

        /// <summary>干支年（以正月初一为界）。</summary>
        public static string GengZhiYear(int lunarYear)
        {
            int off = (lunarYear - 4) % 60;
            if (off < 0) off += 60;
            return Gan[off % 10] + Zhi[off % 12];
        }

        public static string Animal(int lunarYear)
        {
            int off = (lunarYear - 4) % 12;
            if (off < 0) off += 12;
            return Animals[off];
        }

        /// <summary>干支纪日。</summary>
        public static string GengZhiDay(DateTime solar)
        {
            long offset = (long)(solar.Date - new DateTime(1900, 1, 1)).TotalDays;
            long i = offset + 40;
            int g = (int)(i % 10), z = (int)(i % 12);
            if (g < 0) g += 10;
            if (z < 0) z += 12;
            return Gan[g] + Zhi[z];
        }

        /// <summary>公历节日（含法定节假日标记）。</summary>
        public static string SolarFestival(int month, int day)
        {
            string key = month + "-" + day;
            switch (key)
            {
                case "1-1": return "元旦";
                case "2-14": return "情人节";
                case "3-8": return "妇女节";
                case "3-12": return "植树节";
                case "4-1": return "愚人节";
                case "5-1": return "劳动节";
                case "5-4": return "青年节";
                case "6-1": return "儿童节";
                case "7-1": return "建党节";
                case "8-1": return "建军节";
                case "9-10": return "教师节";
                case "10-1": return "国庆节";
                case "12-24": return "平安夜";
                case "12-25": return "圣诞节";
                default: return "";
            }
        }

        /// <summary>农历节日。</summary>
        public static string LunarFestival(int month, int day, bool isLeap)
        {
            if (isLeap) return "";
            switch (month + "-" + day)
            {
                case "1-1": return "春节";
                case "1-15": return "元宵节";
                case "2-2": return "龙抬头";
                case "5-5": return "端午节";
                case "7-7": return "七夕";
                case "7-15": return "中元节";
                case "8-15": return "中秋节";
                case "9-9": return "重阳节";
                case "12-8": return "腊八节";
                case "12-23": return "北方小年";
                case "12-24": return "南方小年";
                case "12-30": return "除夕";
                default: return "";
            }
        }

        /// <summary>农历全年最后一天（腊月廿九或三十）＝除夕候选。</summary>
        public static bool IsLunarYearLastDay(LunarDate d)
        {
            return d.Month == 12 && !d.IsLeapMonth &&
                   d.Day == (LeapMonth(d.Year) == 12 ? LeapDays(d.Year) : MonthDays(d.Year, 12));
        }
    }
}