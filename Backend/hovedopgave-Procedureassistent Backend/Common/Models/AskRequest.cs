namespace Common.Models;

public class AskRequest
{
    public string Question { get; set; } = string.Empty;

  
    public List<ChatTurn> History { get; set; } = new();

    // Demo-tilstand: "medarbejder" viser, hvad en medarbejder uden adgang til lederdokumenter ville få
    public string? ViewAs { get; set; }
}
