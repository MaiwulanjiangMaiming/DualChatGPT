import AppKit
import CoreImage

let folder = URL(fileURLWithPath: CommandLine.arguments[1])
let source = folder.deletingLastPathComponent().appendingPathComponent("base")
let palette: [String: (CGFloat, CGFloat, CGFloat)] = [
    "rose": (1, 0.10, 0.45), "mint": (0.03, 0.78, 0.21), "orange": (1, 0.32, 0.01),
    "indigo": (0.055, 0.02, 0.28), "red": (0.87, 0.025, 0.01)
]
func channel(_ intensity: CGFloat) -> CIVector {
    CIVector(x: 1 - intensity, y: 0, z: intensity, w: 0)
}
let context = CIContext()
let space = CGColorSpace(name: CGColorSpace.sRGB)!
for name in ["blue","teal","purple","yellow","white"] + palette.keys.sorted() {
    let base = palette[name] == nil ? name : "blue"
    var input = CIImage(contentsOf: source.appendingPathComponent(base + ".png"))!
    // Match the official 80–81 px knot on a 128 px canvas. Feather only
    // in the solid background between the knot and the rounded edges.
    let scale: CGFloat = 644.0 / 608.0
    let center = input.extent.midX
    let offset = center * (1 - scale)
    let enlarged = input.transformed(by: CGAffineTransform(a: scale, b: 0, c: 0, d: scale, tx: offset, ty: offset))
    let core = CIFilter(name: "CIRadialGradient", parameters: [
        "inputCenter": CIVector(x: center, y: center),
        "inputRadius0": 360, "inputRadius1": 410,
        "inputColor0": CIColor.white, "inputColor1": CIColor.black
    ])!.outputImage!.cropped(to: input.extent)
    input = enlarged.applyingFilter("CIBlendWithMask", parameters: [
        kCIInputBackgroundImageKey: input, kCIInputMaskImageKey: core
    ]).cropped(to: input.extent)
    if let rgb = palette[name] {
        input = input.applyingFilter("CIColorMatrix", parameters: [
            "inputRVector": channel(rgb.0), "inputGVector": channel(rgb.1), "inputBVector": channel(rgb.2)
        ])
    }
    // Blend two restrained tonal variations, preserving the knot and alpha.
    let mask = CIFilter(name: "CILinearGradient", parameters: [
        "inputPoint0": CIVector(x: 300,y: 930), "inputPoint1": CIVector(x: 724,y: 94),
        "inputColor0": CIColor.white, "inputColor1": CIColor.black
    ])!.outputImage!.cropped(to: input.extent)
    func tone(_ factor: CGFloat, _ lift: CGFloat) -> CIImage {
        input.applyingFilter("CIColorMatrix", parameters: [
            "inputRVector": CIVector(x: factor, y: 0, z: 0, w: lift),
            "inputGVector": CIVector(x: 0, y: factor, z: 0, w: lift),
            "inputBVector": CIVector(x: 0, y: 0, z: factor, w: lift)
        ])
    }
    let dark = name == "white" ? tone(0.86,0) : input.applyingFilter("CIGammaAdjust", parameters:["inputPower":1.12])
    let output = tone(0.98,0.02).applyingFilter("CIBlendWithMask", parameters: [
        kCIInputBackgroundImageKey: dark, kCIInputMaskImageKey: mask
    ])
    try context.writePNGRepresentation(of: output, to: folder.appendingPathComponent(name + ".png"),
        format: .RGBA8, colorSpace: space)
}
