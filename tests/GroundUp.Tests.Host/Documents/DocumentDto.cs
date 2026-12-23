namespace GroundUp.Tests.Host.Documents;

public class DocumentDto
{
    public Guid Id { get; set; }

    public Guid TeamId { get; set; }

    public Guid? FolderId { get; set; }

    public string Title { get; set; } = string.Empty;
}
