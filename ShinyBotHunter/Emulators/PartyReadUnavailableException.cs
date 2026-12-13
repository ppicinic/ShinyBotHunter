namespace ShinyBotHunter.Emulators
{
    // Normal for the in-battle party, which holds real data only in a battle, so it is distinct from a transport
    // failure: callers that poll treat it as "not yet", callers that require a party let it propagate.
    public class PartyReadUnavailableException : Exception
    {
        public PartyReadUnavailableException(string message) : base(message) { }
    }
}
