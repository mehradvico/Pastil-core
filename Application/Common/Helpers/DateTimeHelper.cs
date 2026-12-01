using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Application.Common.Helpers
{
    public static class DateTimeHelper
    {
        public static string ToJalaliDate(this DateTime date)
        {
            var calendar = new PersianCalendar();
            return string.Create(CultureInfo.InvariantCulture,
                $"{calendar.GetYear(date):D4}/{calendar.GetMonth(date):D2}/{calendar.GetDayOfMonth(date):D2}");
        }

        public static string ToJalaliDateTime(this DateTime date) =>
            date.ToJalaliDate() + " " + date.ToString("HH:mm", CultureInfo.InvariantCulture);

        public static async Task<string> ToShortDateAsync(this DateTime input)
        {
            string result = "";
            await Task.Run(() =>
            {
                result = ToShortDate(input);
            });
            return result;
        }
        public static string ToShortDate(this DateTime? input)
        {
            string result = "";

            if (input != null)
            {
                result = input.ToShortDate();
            }
            return result;

        }
        public static string ToShortDate(this DateTime input)
        {
            return input.ToString("yyyy/MM/dd");
        }
        //public static string ToPersian(this DateTime datetime)
        //{
        //    if (datetime != default(DateTime))
        //        return Number.ConvertToLatin(Calendar.ConvertToPersian(datetime).Simple.ToString());
        //    return "";
        //}
    }
}
