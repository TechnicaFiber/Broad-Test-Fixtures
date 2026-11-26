namespace BoardlyApp.Services
{
    public class TestItem
    {
        public string ConnectorId { get; set; } = string.Empty;
        public string TestName { get; set; } = string.Empty;
        public string ExpectedValue { get; set; } = string.Empty;
        public string MinValue { get; set; } = string.Empty;
        public string MaxValue { get; set; } = string.Empty;
        public string MeasuredValue { get; set; } = string.Empty;
        public string Status { get; set; } = "PENDING"; // PENDING, PASS, FAIL, RUNNING
        public string TargetIpOrDrive { get; set; } = string.Empty;
        public TestType Type { get; set; }
    }

    public enum TestType
    {
        EthernetPing,
        UsbReadWrite,
        Rs232Serial,
        PowerCheck,
        RelayContact,
        RelayGpio,
        Stm32Flashing,
        UartLoopback
    }
}
