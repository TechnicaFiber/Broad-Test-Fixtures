using System;
using System.Threading.Tasks;

namespace BoardlyApp.Services
{
    public class RelayBoardTestService
    {
        private readonly Random _random = new Random();

        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunPowerCheckAsync(string itemCode, string nominalVal, double minLimit, double maxLimit)
        {
            await Task.Delay(300);

            double target = (minLimit + maxLimit) / 2.0;
            double variance = (maxLimit - minLimit) * 0.08;
            double measured = Math.Round(target + (_random.NextDouble() * 2 - 1) * variance, 2);

            bool isPass = measured >= minLimit && measured <= maxLimit;
            string valueStr = $"{measured:F2} V";
            string log = $"[{itemCode}] Relay Power Rail Check: {measured:F2} V (Nominal: {nominalVal}, Limits: {minLimit:F2}V - {maxLimit:F2}V)";

            return (isPass, valueStr, log);
        }

        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunRelayChannelTestAsync(int channelNum)
        {
            await Task.Delay(250); // Simulate BTF GPIO actuation & BTF ADC Vdrop measurement

            double vDrop = Math.Round(0.012 + _random.NextDouble() * 0.035, 3);
            bool isPass = vDrop < 0.10;

            string valueStr = $"{vDrop:F3} V (Vdrop)";
            string log = $"[RLY-CH-{channelNum:D2}] Relay Channel {channelNum} Actuation: Contact Closed, Contact Vdrop={vDrop:F3}V (< 0.10V Limit)";

            return (isPass, valueStr, log);
        }

        public async Task<(bool Pass, string MeasuredValue, string DetailLog)> RunRelayGpioTestAsync(string connectorId, string expectedState)
        {
            await Task.Delay(120); // Simulate Relay GPIO High/Low toggle and status read

            string measured = expectedState; // In simulation mode, GPIO response matches expected state
            bool isPass = string.Equals(measured, expectedState, StringComparison.OrdinalIgnoreCase);

            string valueStr = measured;
            string log = $"[{connectorId}] Relay GPIO Test: Expected={expectedState}, Measured={measured}";

            return (isPass, valueStr, log);
        }
    }
}
