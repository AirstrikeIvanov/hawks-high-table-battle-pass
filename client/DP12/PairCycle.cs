namespace Hawks.DP12;

// A pair follows the weapon and the actual remaining cartridge, not a pooled
// FireOperation. Replacing that cartridge or priming both chambers starts fresh.
internal sealed class PairCycle
{
    string pending;

    public Stroke Plan(string left, string right, bool reserve)
    {
        if (left == null && right == null)
            return null;
        bool second = pending != null && (pending == left || pending == right);
        int barrel = second ? (left == pending ? 0 : 1) : (left == null ? 1 : 0);
        string other = barrel == 0 ? right : left;
        return new Stroke(this, barrel, other, second, reserve);
    }

    internal sealed class Stroke
    {
        readonly PairCycle owner;
        readonly string remaining;
        public readonly int Barrel;
        public readonly bool Second,
            Pump;
        public bool Fired { get; private set; }
        public bool Ejected { get; private set; }
        public bool Fed { get; private set; }
        public bool Ended { get; private set; }
        public bool CanQueue => Fired && !Pump && remaining != null && !Ended;

        internal Stroke(PairCycle owner, int barrel, string other, bool second, bool reserve)
        {
            this.owner = owner;
            Barrel = barrel;
            remaining = other;
            Second = second;
            // A lone round with reserve shells needs a recovery stroke to avoid
            // leaving both chambers empty. A lone final shell cannot start a pair.
            Pump = second || (other == null && reserve);
        }

        public bool Commit()
        {
            if (Fired || Ended)
                return false;
            Fired = true;
            owner.pending = Pump ? null : remaining;
            return true;
        }

        public bool Eject()
        {
            if (!Fired || !Pump || Ejected || Ended)
                return false;
            return Ejected = true;
        }

        public bool Feed()
        {
            if (!Ejected || Fed || Ended)
                return false;
            return Fed = true;
        }

        public bool Finish()
        {
            if (!Fired || Ended || (Pump && !Fed))
                return false;
            return Ended = true;
        }
    }
}
