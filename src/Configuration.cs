using ActionEffectRange.Actions.Data.Template;
using Dalamud.Configuration;
using Newtonsoft.Json;
namespace ActionEffectRange
{
    [Serializable]
    public partial class Configuration : IPluginConfiguration
    {
        public int Version { get; set; } = 3;

        public bool Enabled = true;
        public bool EnabledPvP = true;

        public bool DrawBeneficial = true;
        public Vector4 BeneficialColour = new(.5f, .5f, 1, 1);
        public bool DrawHarmful = true;
        public Vector4 HarmfulColour = new(1, .5f, .5f, 1);

        // Pets' actions, by the job of the player (named pets only)
        public bool DrawPetsAcnSmn = true;
        public bool DrawPetsSch = true;
        public bool DrawPetsMch = true;
        public bool DrawPetsDrk = true;
        public bool DrawPetsBst = true;
        public bool DrawPetsOther = true;

        // Before version 2: replaced by the DrawPets* options above
        public bool DrawACNPets = true;
        public bool DrawSummonedCompanions = true;
        public bool DrawGT = true;
        public bool DrawEx = false;
        
        public int LargeDrawOpt = 0;    // 0 - normal, 1 - no draw, 2 - ring only
        public int LargeThreshold = 15;
        [JsonIgnore] public static readonly string[] LargeDrawOptions 
            = new string[] { "Draw normally", "Do not draw", "Draw outline (outer ring) only" };

        public bool OuterRing = true;
        public int Thickness = 2;

        public bool Filled = true;
        public float FillAlpha = .1f;

        public int NumSegments = 100;   // smoothness

        // Draw with the Pictomancy DirectX renderer instead of ImGui
        public bool UsePictomancy = false;
        public bool PictomancyHideUnderUi = true;   // mask the drawings under the game UI
        public int PictomancyMaxAlpha = 255;        // max opacity of all drawings (0-255)
        public PictomancyMode PictomancyMode = PictomancyMode.Overlay;
        // Overlay mode
        public bool PictomancyOcclusion = false;    // hidden behind characters and scenery
        public float PictomancyOccludedAlpha = 0f;  // opacity of the hidden parts
        public float PictomancyOcclusionTolerance = .5f;    // metres, for uneven ground
        // Projection mode
        public float PictomancyProjectionHeight = 3f;   // metres above and below the shape
        // Game markers mode
        public bool GameVfxPlain = true;        // omens without intro animation, in greys
        // Shapes without a game marker: drawn with this mode (overlay or projection)
        //  and this fill opacity (the fill opacity is the markers' one)
        public PictomancyMode PictomancyFallbackMode = PictomancyMode.Overlay;
        public float GameVfxFallbackFillAlpha = .1f;

        // Old (version 2): replaced by PictomancyMode.Projection
        public bool PictomancyProjection = false;

        public float DrawDelay = .4f;
        public float PersistSeconds = 1;

        public bool DrawWhenCasting = false;
        public Vector4 DrawWhenCastingColour = new(1f, 1f, .5f, 1);
        public bool DrawWhenCastingUntilCastEnd = true;

        public uint[] ActionBlacklist 
            = Array.Empty<uint>();
        public AoETypeDataItem[] AoETypeList 
            = Array.Empty<AoETypeDataItem>();
        public ConeAoEAngleDataItem[] ConeAoeAngleList 
            = Array.Empty<ConeAoEAngleDataItem>();
        public ActionStyleDataItem[] ActionStyleList
            = Array.Empty<ActionStyleDataItem>();

        public bool LogDebug = false;


        public bool ShouldDrawPetActions(Helpers.PetGroup group)
            => group switch
            {
                Helpers.PetGroup.AcnSmn => DrawPetsAcnSmn,
                Helpers.PetGroup.Sch => DrawPetsSch,
                Helpers.PetGroup.Mch => DrawPetsMch,
                Helpers.PetGroup.Drk => DrawPetsDrk,
                Helpers.PetGroup.Bst => DrawPetsBst,
                Helpers.PetGroup.Other => DrawPetsOther,
                _ => true,
            };

        // Mode of the DirectX renderer: in the game markers mode, the fallback mode
        public PictomancyMode PictomancyDxMode()
            => PictomancyMode != PictomancyMode.GameMarkers ? PictomancyMode
                : PictomancyFallbackMode == PictomancyMode.Projection
                    ? PictomancyMode.Projection : PictomancyMode.Overlay;

        // Bring older saved configurations up to date
        public void Migrate()
        {
            if (Version < 2)
            {
                DrawPetsAcnSmn = DrawPetsSch = DrawACNPets;
                DrawPetsMch = DrawPetsDrk = DrawPetsBst = DrawPetsOther = DrawSummonedCompanions;
                Version = 2;
                Save();
            }
            if (Version < 3)
            {
                if (PictomancyProjection) PictomancyMode = PictomancyMode.Projection;
                PictomancyProjection = false;
                Version = 3;
                Save();
            }
        }

        public void Save()
        {
            saveRequestedAt = -1;
            PluginInterface.SavePluginConfig(this);
        }

        // Config UI changes (e.g. each step of a slider) are written to the file
        //  once, a moment after the last change
        private const double SaveDelay = 1;
        private double saveRequestedAt = -1;

        public void SaveSoon() => saveRequestedAt = Game.Now;

        // Called every frame
        public void SaveIfRequested()
        {
            if (saveRequestedAt >= 0 && Game.Now - saveRequestedAt >= SaveDelay)
                Save();
        }
    }

    // How the Pictomancy library draws (Config.UsePictomancy)
    public enum PictomancyMode
    {
        Overlay = 0,        // flat shapes drawn over the scene
        Projection = 1,     // shapes projected onto the terrain
        GameMarkers = 2,    // the game's own AoE markers (omens)
    }
}
