using System.Globalization;

namespace KeyvalusStudio.Core.Models;

public class CommandStatModel
{
    public long Calls { get; set; }

    /// <summary>Total time spent running the command (INFO "usec").</summary>
    public long Microseconds { get; set; }

    /// <summary>INFO "usec_per_call".</summary>
    public decimal MicrosecondsPerCall { get; set; }

    /// <summary>Calls refused before running (ACL, OOM, wrong arguments...); Redis 6.2+, else null.</summary>
    public long? RejectedCalls { get; set; }

    /// <summary>Calls that ran and returned an error; Redis 6.2+, else null.</summary>
    public long? FailedCalls { get; set; }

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
                    Microseconds = long.Parse(c[1], CultureInfo.InvariantCulture);
                    break;
                case "rejected_calls":
                    RejectedCalls = long.Parse(c[1], CultureInfo.InvariantCulture);
                    break;
                case "failed_calls":
                    FailedCalls = long.Parse(c[1], CultureInfo.InvariantCulture);
                    break;
                case "usec_per_call":
                    // INFO uses "." as the decimal point whatever the user's locale.
                    MicrosecondsPerCall = decimal.Parse(c[1], NumberStyles.Number, CultureInfo.InvariantCulture);
                    break;
            }
        }
    }
}