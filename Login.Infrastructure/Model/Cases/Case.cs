using Login.Infrastructure.Data.Identity;
using Login.Infrastructure.Model.Parametros;

namespace Login.Infrastructure.Model.Cases;

public class Case
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string DemandanteRoleId { get; set; } = null!;
    public AppRole DemandanteRole { get; set; } = null!;

    // Solo aplica a casos de restitución del demandante Davivienda (ver
    // CasesController/case-create.ts) — por eso es opcional, el resto de
    // casos nunca lo usan.
    public Guid? CoordinatorId { get; set; }
    public Coordinador? Coordinator { get; set; }

    // Número de carpeta física del despacho. Solo se fija al crear el caso
    // (CreateCaseRequest) — UpdateCaseRequest no lo incluye a propósito, así
    // que no hay forma de cambiarlo después desde la API.
    public string? FolderNumber { get; set; }

    // Carpeta de Google Drive del caso (creada por la app, no editable a
    // mano). Null hasta que se crea la carpeta desde CaseEdit.
    public string? DriveFolderId { get; set; }

    public CaseProcess Process { get; set; } = new();
    public CaseFinancial? FinancialInfo { get; set; }
    public CaseMeasures? Measures { get; set; }
    public CaseStages? Stages { get; set; }
    public CaseAuction? Auction { get; set; }
    public CaseClosure? Closure { get; set; }

    public List<CaseParty> Parties { get; set; } = [];
    public List<CaseProcessStage> ProcessStages { get; set; } = [];
    public List<CaseProceduralNote> ProceduralNotes { get; set; } = [];
}
