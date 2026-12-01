using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskForma
{
    sealed class CalendarHighlight
    {
        public string Name;
        public DateTime Date;
        public string Distance(DateTime today)
        {
            int days=(Date-today.Date).Days;
            return days==0 ? "今天" : "还有 "+days+" 天";
        }
    }
    static class CalendarHighlights
    {
        static readonly string[] Terms={"小寒","大寒","立春","雨水","惊蛰","春分","清明","谷雨","立夏","小满","芒种","夏至",
            "小暑","大暑","立秋","处暑","白露","秋分","寒露","霜降","立冬","小雪","大雪","冬至"};
        // Gregorian dates in China Standard Time from the Hong Kong Observatory annual conversion tables.
        static readonly Dictionary<int,int[]> Dates=new Dictionary<int,int[]>
        {
            {2026,new[]{5,20,4,18,5,20,5,20,5,21,5,21,7,23,7,23,7,23,8,23,7,22,7,22}},
            {2027,new[]{5,20,4,19,6,21,5,20,6,21,6,21,7,23,8,23,8,23,8,23,7,22,7,22}},
            {2028,new[]{6,20,4,19,5,20,4,19,5,20,5,21,6,22,7,22,7,22,8,23,7,22,6,21}}
        };
        public static IEnumerable<CalendarHighlight> SolarTerms(int year)
        {
            int[] dates;
            if(!Dates.TryGetValue(year,out dates)) yield break;
            for(int i=0;i<dates.Length;i++)
                yield return new CalendarHighlight {Name=Terms[i],Date=new DateTime(year,i/2+1,dates[i])};
        }
        public static CalendarHighlight NextTerm(DateTime day)
        {
            return SolarTerms(day.Year).Concat(SolarTerms(day.Year+1)).FirstOrDefault(term=>term.Date>=day.Date);
        }
        public static IEnumerable<string> Festivals(DateTime day,LunarDate lunar)
        {
            if(lunar.Festival.Length>0) yield return lunar.Festival;
            int[] dates;
            if(day.Month==4 && Dates.TryGetValue(day.Year,out dates) && dates[6]==day.Day) yield return "清明";
            var observance=Observance(day);
            if(observance.Length>0) yield return observance;
        }
        static string Observance(DateTime day)
        {
            switch(day.Month*100+day.Day)
            {
                case 214: return "情人节";
                case 1031: return "万圣夜";
                case 1224: return "平安夜";
                case 1225: return "圣诞节";
            }
            if(day.DayOfWeek==DayOfWeek.Sunday)
            {
                if(day.Month==5 && day.Day>=8 && day.Day<=14) return "母亲节";
                if(day.Month==6 && day.Day>=15 && day.Day<=21) return "父亲节";
            }
            return "";
        }
        public static IEnumerable<CalendarHighlight> UpcomingFestivals(DateTime today)
        {
            int remaining=3;
            for(var day=today.Date;day<DateTime.MaxValue.Date && day-today.Date<TimeSpan.FromDays(370);day=day.AddDays(1))
            {
                foreach(var name in Festivals(day,LunarDate.For(day)))
                {
                    yield return new CalendarHighlight {Name=name,Date=day};
                    if(--remaining==0) yield break;
                }
            }
        }
    }
}
