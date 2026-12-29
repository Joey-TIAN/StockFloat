using System;

namespace StockFloat
{
    public sealed class Quote
    {
        public string Symbol, Name;
        public double Price, Previous, Open, High, Low, Volume, Amount;
        public DateTime Time;
    }

    public sealed class Bar
    {
        public DateTime Time;
        public double Open, High, Low, Close, Volume, Amount;
    }

    internal sealed class Signal
    {
        public string Title, Detail, Values;
        public int Tone;
        public double[] Plot, Plot2, Plot3;
    }
}
