using System;

namespace DeskForma
{
    public partial class Agenda
    {
        public bool OccursOn(DateTime date)
        {
            return Day!=DateTime.MinValue && date.Date>=Day.Date &&
                (EveryYear ? Anniversary(date.Year)==date.Date : Day.Date==date.Date);
        }

        internal DateTime? Upcoming(DateTime date)
        {
            if(Day==DateTime.MinValue) return null;
            if(Day.Date>=date.Date) return Day.Date;
            if(!EveryYear) return null;
            var current=Anniversary(date.Year);
            if(current>=date.Date) return current;
            return date.Year<9999 ? (DateTime?)Anniversary(date.Year+1) : null;
        }

        DateTime Anniversary(int year)
        {
            return new DateTime(year,Day.Month,Math.Min(Day.Day,DateTime.DaysInMonth(year,Day.Month)));
        }

        DateTime AlertFor(DateTime date)
        {
            var local=date.Date.AddMinutes(Minute<0 ? 9*60 : Math.Min(Minute,1439));
            return local.AddMinutes(-Math.Min(1439,Math.Max(0,Lead))).ToUniversalTime();
        }

        internal bool TakeAlert(DateTime utc)
        {
            if(Lead<0 || Day==DateTime.MinValue) return false;
            if(!EveryYear)
            {
                if(Notified || AlertUtc>utc) return false;
                Notified=true;return true;
            }
            var local=utc.ToLocalTime().Date;
            var yesterday=local>DateTime.MinValue.Date ? local.AddDays(-1) : local;
            var day=Upcoming(yesterday);
            if(!day.HasValue || day.Value<=LastNotifiedDay || AlertFor(day.Value)>utc) return false;
            LastNotifiedDay=day.Value;return true;
        }

        internal DateTime? NextAlert(DateTime utc)
        {
            if(Lead<0 || Day==DateTime.MinValue) return null;
            if(!EveryYear) return Notified ? (DateTime?)null : AlertUtc;
            var day=Upcoming(utc.ToLocalTime().Date);
            if(day.HasValue && day.Value<=LastNotifiedDay)
                day=day.Value<DateTime.MaxValue.Date ? Upcoming(day.Value.AddDays(1)) : null;
            return day.HasValue ? (DateTime?)AlertFor(day.Value) : null;
        }
    }
}
