// Gate for the developer tools (F1 debug overlay, F2/F4 time speed, F3 driving tuning, F5 coords).
// Always on, in every build (user decision 2026-11-01: test builds go to friends and need F1).
// Flip Enabled back to a condition here if a public release ever needs the tools hidden.
public static class DevMode
{
    public static bool Enabled => true;
}
