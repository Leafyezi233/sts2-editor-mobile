namespace MegaCrit.Sts2.Core.Models.Characters
{
    public class Ironclad { }
    public sealed class Silent { }
    public sealed class Defect { }
    public sealed class Regent { }
    public sealed class Necrobinder { }
}
namespace MegaCrit.Sts2.Core.Models.CardPools
{
    public class IroncladCardPool { }
    public sealed class SilentCardPool { }
    public sealed class DefectCardPool { }
    public sealed class RegentCardPool { }
    public sealed class NecrobinderCardPool { }
    public sealed class ColorlessCardPool { }
}
namespace MegaCrit.Sts2.Core.Models.RelicPools
{
    public class SharedRelicPool { }
}
namespace FixtureSameAssembly
{
    public sealed class Ironclad { }
    public sealed class IroncladCardPool { }
    public sealed class SharedRelicPool { }
    public sealed class IroncladSubclass : MegaCrit.Sts2.Core.Models.Characters.Ironclad { }
    public sealed class SharedSubclass : MegaCrit.Sts2.Core.Models.RelicPools.SharedRelicPool { }
}
