namespace World.Core.Dialog;

/// <summary>Where an NPC answer came from. Sent with every answer so the client (and tests) can tell model text from template text.</summary>
public enum DialogSource : byte
{
    /// <summary>Validated, grounded model answer.</summary>
    Llm = 0,
    /// <summary>Template answer, no model configured (Steam Frame standalone, gate step 6).</summary>
    Fallback = 1,
    /// <summary>Model too slow: spoken text did not start in time, or the whole answer took too long.</summary>
    Timeout = 2,
    /// <summary>Model output was not valid JSON for the schema, or cited a fact the NPC does not have.</summary>
    Invalid = 3,
    /// <summary>Valid JSON, but the text says things the cited facts do not contain (FactCheck).</summary>
    Ungrounded = 4,
    /// <summary>Model server unreachable or returned an error.</summary>
    Unavailable = 5,
    /// <summary>Dialog queue full, or this player already waits for an answer.</summary>
    Busy = 6,
    /// <summary>The NPC learned something while the model was answering: the answer is outdated and discarded.</summary>
    Stale = 7,
}

public static class Jobs
{
    public static string German(Sim.Job job) => job switch
    {
        Sim.Job.Farmer => "Bauer",
        Sim.Job.Woodcutter => "Holzfäller",
        Sim.Job.Sawyer => "Säger",
        Sim.Job.Builder => "Baumeister",
        _ => "Dorfbewohner",
    };
}
