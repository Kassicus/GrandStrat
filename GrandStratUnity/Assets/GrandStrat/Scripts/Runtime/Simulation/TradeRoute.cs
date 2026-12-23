namespace GrandStrat.Simulation
{
    /// <summary>Why a trade route came to an end.</summary>
    public enum RouteEnd
    {
        /// <summary>The buyer closed it.</summary>
        Closed,

        /// <summary>The two countries went to war.</summary>
        War,

        /// <summary>One of the two has no land left.</summary>
        Gone,

        /// <summary>It had carried nothing for months.</summary>
        Idle,
    }

    /// <summary>What stops a trade route being opened.</summary>
    public enum RouteBlock
    {
        None,

        /// <summary>There is no such seller, buyer or resource, or the two are one country, or one of them has no land.</summary>
        Invalid,

        /// <summary>The two are at war.</summary>
        AtWar,

        /// <summary>The buyer already buys this from this seller.</summary>
        AlreadyOpen,
    }

    /// <summary>
    /// A standing arrangement for one country to sell a resource to another. How much it carries
    /// is worked out each month: what the buyer is short of, as far as the seller has it to spare.
    /// </summary>
    public sealed class TradeRoute
    {
        internal TradeRoute(int exporter, int importer, int resource)
        {
            Exporter = exporter;
            Importer = importer;
            Resource = resource;
        }

        /// <summary>The country that sells.</summary>
        public int Exporter { get; }

        /// <summary>The country that buys.</summary>
        public int Importer { get; }

        public int Resource { get; }

        /// <summary>How many units it carried last month, or is expected to carry in the first.</summary>
        public double Amount { get; internal set; }

        /// <summary>What the buyer pays for a unit, shipping included.</summary>
        public double Price { get; internal set; }

        /// <summary>What it is worth a month, in millions of dollars: the buyer's cost and the seller's earnings.</summary>
        public double Value => Amount * Price;

        /// <summary>How many months in a row it has carried nothing.</summary>
        public int IdleMonths { get; internal set; }

        public bool IsClosed { get; internal set; }
    }
}
