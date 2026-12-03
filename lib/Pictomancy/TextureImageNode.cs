using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes.Simplified;

namespace Pictomancy;

/// <summary>
/// WARNING: This is a non-owning texture image node.
/// This node is meant to reference a texture that is owned elsewhere.
/// </summary>
public unsafe class TextureImageNode : SimpleImageNode
{
    public void SetTexture(Texture* texture)
    {
        var asset = PartsList[0]->UldAsset;
        asset->AtkTexture.KernelTexture = texture;
        asset->AtkTexture.TextureType = TextureType.KernelTexture;
    }

    // KamiToolKit 3: single Dispose(isNativeDestructor) overload. As upstream,
    //  the base is only disposed from managed code (the texture is not owned)
    protected override void Dispose(bool isNativeDestructor)
    {
        if (!isNativeDestructor)
        {
            base.Dispose(isNativeDestructor);
        }
    }
}
