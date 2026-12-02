using ModularContext;

namespace Sample.Auditing;

[DbModule("Auditing", Schema = "audit")]
public sealed partial class AuditingModule;
