using System.Globalization;

namespace KeyvalusStudio.Core.Models;

public class CommandStatModel
{
    public long Calls { get; set; }

    public long UsedSeconds { get; set; }

    public decimal UsedSecondsPerCall { get; set; }

    public CommandStatModel(string value)
    {
        var props = value.Split(',');

        for (int i = 0; i < props.Length; i++)
        {
            var c = props[i].Split('=');

            switch (c[0])
            {
                case "calls":
                    Calls = long.Parse(c[1], CultureInfo.InvariantCulture);
                    break;
                case "usec":
                    UsedSeconds = long.Parse(c[1], CultureInfo.InvariantCulture);
                    break;
                case "usec_per_call":
                    // INFO uses "." as the decimal point whatever the user's locale.
                    UsedSecondsPerCall = decimal.Parse(c[1], NumberStyles.Number, CultureInfo.InvariantCulture);
                    break;
            }
        }
    }
}