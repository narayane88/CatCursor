using WpfColor = System.Windows.Media.Color;

namespace CatCursor.Models;

public enum CompanionSpecies
{
    Cat,
    Shiba,
    Bunny
}

public enum CoatPattern
{
    Solid,
    Tabby,
    Calico,
    Tuxedo,
    ShibaCoat,
    BunnyCoat
}

public sealed record CompanionStyle(
    string Id,
    string Name,
    string Tagline,
    CompanionSpecies Species,
    CoatPattern Pattern,
    WpfColor BodyColor,
    WpfColor SecondaryColor,
    WpfColor AccentPatchColor,
    WpfColor CreaseColor,
    WpfColor EyeRingColor,
    WpfColor EyePupilColor,
    bool HollowRingEyes,
    WpfColor InnerEarColor,
    WpfColor NoseColor,
    WpfColor PawPrintColor,
    WpfColor DotColor
)
{
    private static WpfColor Hex(string hex) => (WpfColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);

    public static IReadOnlyList<CompanionStyle> All { get; } =
    [
        new CompanionStyle(
            Id: "black-cat",
            Name: "Shadow Cat",
            Tagline: "Classic jet-black cat with glowing golden eyes",
            Species: CompanionSpecies.Cat,
            Pattern: CoatPattern.Solid,
            BodyColor: Hex("#0D0D10"),
            SecondaryColor: Hex("#0D0D10"),
            AccentPatchColor: Hex("#0D0D10"),
            CreaseColor: Hex("#464652"),
            EyeRingColor: Hex("#E8A825"),
            EyePupilColor: Hex("#0D0D10"),
            HollowRingEyes: true,
            InnerEarColor: Hex("#18181E"),
            NoseColor: Hex("#0D0D10"),
            PawPrintColor: Hex("#1F1F26"),
            DotColor: Hex("#0D0D10")
        ),
        new CompanionStyle(
            Id: "cloud-3d",
            Name: "Cloud 3D Kitty",
            Tagline: "Fluffy silver-gray 3D plush kitten with glossy sky-blue eyes & pink nose",
            Species: CompanionSpecies.Cat,
            Pattern: CoatPattern.Tuxedo,
            BodyColor: Hex("#A6ACB8"),
            SecondaryColor: Hex("#EFF2F7"),
            AccentPatchColor: Hex("#D4D9E3"),
            CreaseColor: Hex("#7C8290"),
            EyeRingColor: Hex("#5DAEEB"),
            EyePupilColor: Hex("#0D111A"),
            HollowRingEyes: true,
            InnerEarColor: Hex("#E6A3AE"),
            NoseColor: Hex("#E8859A"),
            PawPrintColor: Hex("#8F95A3"),
            DotColor: Hex("#5DAEEB")
        ),
        new CompanionStyle(
            Id: "tuxedo-cat",
            Name: "Tuxedo Cat",
            Tagline: "Dapper black coat with crisp white bib & mittens",
            Species: CompanionSpecies.Cat,
            Pattern: CoatPattern.Tuxedo,
            BodyColor: Hex("#14151B"),
            SecondaryColor: Hex("#F7F7FA"),
            AccentPatchColor: Hex("#F7F7FA"),
            CreaseColor: Hex("#4C4E5A"),
            EyeRingColor: Hex("#57C983"),
            EyePupilColor: Hex("#14151B"),
            HollowRingEyes: true,
            InnerEarColor: Hex("#E89AA9"),
            NoseColor: Hex("#F2A0B0"),
            PawPrintColor: Hex("#2A2C36"),
            DotColor: Hex("#14151B")
        ),
        new CompanionStyle(
            Id: "orange-tabby",
            Name: "Marmalade Tabby",
            Tagline: "Warm ginger tabby with tiger stripes & bright amber eyes",
            Species: CompanionSpecies.Cat,
            Pattern: CoatPattern.Tabby,
            BodyColor: Hex("#F09742"),
            SecondaryColor: Hex("#C9651E"),
            AccentPatchColor: Hex("#FFE7C7"),
            CreaseColor: Hex("#B85818"),
            EyeRingColor: Hex("#231A14"),
            EyePupilColor: Hex("#FFFDF8"),
            HollowRingEyes: false,
            InnerEarColor: Hex("#F7B4A8"),
            NoseColor: Hex("#DF6B6B"),
            PawPrintColor: Hex("#D97A2B"),
            DotColor: Hex("#E66E24")
        ),
        new CompanionStyle(
            Id: "snow-cat",
            Name: "Mochi White",
            Tagline: "Fluffy cream-white kitty with sapphire eyes & rosy ears",
            Species: CompanionSpecies.Cat,
            Pattern: CoatPattern.Solid,
            BodyColor: Hex("#F5F3EE"),
            SecondaryColor: Hex("#E6E1D8"),
            AccentPatchColor: Hex("#F5F3EE"),
            CreaseColor: Hex("#C7C0B5"),
            EyeRingColor: Hex("#3D8BF2"),
            EyePupilColor: Hex("#1B2436"),
            HollowRingEyes: true,
            InnerEarColor: Hex("#F7B8C4"),
            NoseColor: Hex("#F294A8"),
            PawPrintColor: Hex("#D4C9BE"),
            DotColor: Hex("#3D8BF2")
        ),
        new CompanionStyle(
            Id: "calico-cat",
            Name: "Calico Lucky",
            Tagline: "Playful tri-color patched kitty with warm honey eyes",
            Species: CompanionSpecies.Cat,
            Pattern: CoatPattern.Calico,
            BodyColor: Hex("#FAF6F0"),
            SecondaryColor: Hex("#EB8B38"),
            AccentPatchColor: Hex("#242228"),
            CreaseColor: Hex("#C2B8AC"),
            EyeRingColor: Hex("#D9941E"),
            EyePupilColor: Hex("#1C1A1E"),
            HollowRingEyes: true,
            InnerEarColor: Hex("#F5B0BC"),
            NoseColor: Hex("#EB8A9C"),
            PawPrintColor: Hex("#D68542"),
            DotColor: Hex("#EB8B38")
        ),
        new CompanionStyle(
            Id: "sakura-cat",
            Name: "Sakura Kitty",
            Tagline: "Pastel cherry-blossom cat with dreamy berry eyes",
            Species: CompanionSpecies.Cat,
            Pattern: CoatPattern.Solid,
            BodyColor: Hex("#F7B8CA"),
            SecondaryColor: Hex("#E88FA9"),
            AccentPatchColor: Hex("#FFEAF0"),
            CreaseColor: Hex("#CF7490"),
            EyeRingColor: Hex("#5E2B42"),
            EyePupilColor: Hex("#FFFFFF"),
            HollowRingEyes: false,
            InnerEarColor: Hex("#FFE2EB"),
            NoseColor: Hex("#D95B82"),
            PawPrintColor: Hex("#E88AA6"),
            DotColor: Hex("#D95B82")
        ),
        new CompanionStyle(
            Id: "shiba-pup",
            Name: "Shiba Buddy",
            Tagline: "Bouncy toasted-marshmallow shiba pup with curled tail",
            Species: CompanionSpecies.Shiba,
            Pattern: CoatPattern.ShibaCoat,
            BodyColor: Hex("#E39647"),
            SecondaryColor: Hex("#FFF4E3"),
            AccentPatchColor: Hex("#C9782C"),
            CreaseColor: Hex("#A65E1E"),
            EyeRingColor: Hex("#211A16"),
            EyePupilColor: Hex("#FFFFFF"),
            HollowRingEyes: false,
            InnerEarColor: Hex("#F5C4A6"),
            NoseColor: Hex("#211A16"),
            PawPrintColor: Hex("#C97B36"),
            DotColor: Hex("#E04B4B")
        ),
        new CompanionStyle(
            Id: "midnight-bunny",
            Name: "Velvet Bunny",
            Tagline: "Long-eared black sticker bunny with glowing gold eyes",
            Species: CompanionSpecies.Bunny,
            Pattern: CoatPattern.BunnyCoat,
            BodyColor: Hex("#121218"),
            SecondaryColor: Hex("#242430"),
            AccentPatchColor: Hex("#F5F5F8"),
            CreaseColor: Hex("#4A4A5A"),
            EyeRingColor: Hex("#F2B830"),
            EyePupilColor: Hex("#121218"),
            HollowRingEyes: true,
            InnerEarColor: Hex("#362630"),
            NoseColor: Hex("#E88FA4"),
            PawPrintColor: Hex("#262630"),
            DotColor: Hex("#F2B830")
        )
    ];

    public static CompanionStyle GetById(string? id)
    {
        return All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
               ?? All[0];
    }
}
