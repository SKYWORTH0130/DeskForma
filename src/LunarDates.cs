using System;
using System.Globalization;

namespace DeskForma
{
    sealed class LunarDate
    {
        static readonly ChineseLunisolarCalendar Calendar=new ChineseLunisolarCalendar();
        static readonly string[] Months={"正","二","三","四","五","六","七","八","九","十","冬","腊"};
        static readonly string[] Digits={"一","二","三","四","五","六","七","八","九","十"};
        static readonly string[] Stems={"甲","乙","丙","丁","戊","己","庚","辛","壬","癸"};
        static readonly string[] Branches={"子","丑","寅","卯","辰","巳","午","未","申","酉","戌","亥"};
        static readonly string[] Zodiac={"鼠","牛","虎","兔","龙","蛇","马","羊","猴","鸡","狗","猪"};

        public string Year="", Month="", Day="", Festival="";
        public string ShortLabel="";
        public string Description
        {
            get {return Month.Length==0 ? "" : "农历 "+Year+" · "+Month+Day;}
        }

        public static LunarDate For(DateTime day)
        {
            var result=new LunarDate();
            switch(day.Month*100+day.Day)
            {
                case 101: result.Festival="元旦";break;
                case 501: result.Festival="劳动节";break;
                case 1001: result.Festival="国庆节";break;
            }
            if(day<Calendar.MinSupportedDateTime || day>Calendar.MaxSupportedDateTime) return result;
            int year=Calendar.GetYear(day), rawMonth=Calendar.GetMonth(day), number=Calendar.GetDayOfMonth(day);
            int leap=Calendar.GetLeapMonth(year);
            bool isLeap=leap==rawMonth;
            int month=rawMonth-(leap!=0 && rawMonth>=leap ? 1 : 0);
            int cycle=Calendar.GetSexagenaryYear(day), branch=Calendar.GetTerrestrialBranch(cycle)-1;
            result.Year=Stems[Calendar.GetCelestialStem(cycle)-1]+Branches[branch]+"年（"+Zodiac[branch]+"）";
            result.Month=(isLeap ? "闰" : "")+Months[month-1]+"月";
            result.Day=number==10 ? "初十" : number==20 ? "二十" : number==30 ? "三十" :
                (number<10 ? "初" : number<20 ? "十" : "廿")+Digits[(number-1)%10];
            if(!isLeap && result.Festival.Length==0)
            {
                switch(month*100+number)
                {
                    case 101: result.Festival="春节";break;
                    case 115: result.Festival="元宵";break;
                    case 505: result.Festival="端午";break;
                    case 707: result.Festival="七夕";break;
                    case 815: result.Festival="中秋";break;
                    case 909: result.Festival="重阳";break;
                    case 1208: result.Festival="腊八";break;
                }
            }
            if(rawMonth==Calendar.GetMonthsInYear(year) && number==Calendar.GetDaysInMonth(year,rawMonth) && result.Festival.Length==0)
                result.Festival="除夕";
            result.ShortLabel=result.Festival.Length>0 ? result.Festival : number==1 ? result.Month : result.Day;
            return result;
        }
    }
}
