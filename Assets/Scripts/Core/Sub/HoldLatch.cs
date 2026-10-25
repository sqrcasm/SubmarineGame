namespace SubGame.Core
{
    /// <summary>
    /// A held control that acts once per hold: the helm's C, which launches, works the anchor and fires the tow beacon.
    /// While the boat is busy with what a hold started (the anchor running, the cradle lowering or winching in), a hold
    /// kept down is spent, so it can't act again when the boat is free; letting go re-arms it (milestone 2, pass 2: held
    /// on through the anchor's lift, one hold dropped the anchor again at the same quay, or fired the tow on a dry tank).
    /// </summary>
    public struct HoldLatch
    {
        private float held;
        private bool spent;

        /// <summary>How long the control has been held (the dash's hold meter).</summary>
        public float Held => held;

        /// <summary>Every frame: whether the control is down, and whether the boat is busy with a manoeuvre.</summary>
        public void Update(bool down, bool busy, float dt)
        {
            if (!down)
            {
                held = 0f;
                spent = false;
                return;
            }

            held += dt;
            if (busy) spent = true;
        }

        /// <summary>The control can't be read (a menu is open): the hold starts over, and one already spent stays spent.</summary>
        public void Interrupt() => held = 0f;

        /// <summary>True once per hold: the first time it has been held for <paramref name="seconds"/>.</summary>
        public bool Fire(float seconds)
        {
            if (spent || held < seconds) return false;
            spent = true;
            return true;
        }
    }
}
