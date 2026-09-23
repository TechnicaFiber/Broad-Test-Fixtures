using System;
using System.Threading.Tasks;

namespace BoardlyApp.Services
{
    public class PowerSupplyTestService
    {
        private readonly Random _random = new Random();

        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunPowerRailTestAsync(string itemCode, string nominalVal, double minLimit, double maxLimit)
        {
            await Task.Delay(400); // Simulate BTF ADC voltage measurement

            double target = maxLimit;
            string digitsOnly = System.Text.RegularExpressions.Regex.Match(nominalVal, @"\d+(\.\d+)?").Value;
            if (double.TryParse(digitsOnly, out double parsedTarget) && parsedTarget > 0)
            {
                target = parsedTarget;
            }
            else if (minLimit > 0)
            {
                target = (minLimit + maxLimit) / 2.0;
            }

            double variance = target * 0.015; // 1.5% small noise for realistic ADC reading
            if (variance == 0) variance = 0.05;
            double measured = Math.Round(target + (_random.NextDouble() * 2 - 1) * variance, 2);

            bool isPass = measured >= minLimit && measured <= maxLimit;
            string valueStr = $"{measured:F2} V";
            string log = $"[{itemCode}] Power Rail Voltage: {measured:F2} V (Nominal: {nominalVal}, Limits: {minLimit}V - {maxLimit}V)";

            return (isPass, valueStr, log);
        }

        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunPowerGoodTestAsync()
        {
            await Task.Delay(500); // Simulate GPIO Expander signal check

            double signalVal = Math.Round(4.92 + _random.NextDouble() * 0.12, 2);
            bool isPass = signalVal >= 4.5;
            string valueStr = $"ACTIVE HIGH ({signalVal:F2} V)";
            string log = $"[PSB-PWR-03] GPIO Expander Power Good Status: {valueStr}";

            return (isPass, valueStr, log);
        }
    }
}
