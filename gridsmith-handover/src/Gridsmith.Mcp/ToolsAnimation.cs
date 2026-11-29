using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Gridsmith.Mcp;

// Phase 8: animations (documentId is a character id).
public sealed partial class GridsmithTools
{
    [McpServerTool(Name = "list_animations", ReadOnly = true), Description("Lists the fixed animation set (field idle 4, field walk 4, use tool 5, mob move 4, battle idle 4, attack 5, skill 6, defend 3, hurt 3, collapse 5 frames) and, for a character, which it uses and has built. Totals: player 130 frames, woman and townsfolk 64, mob 49. Example: {\"documentId\":\"hero\"}")]
    public CallToolResult ListAnimations(string? documentId = null) => Go("list_animations", A(("documentId", documentId)));

    [McpServerTool(Name = "animate"), Description("Builds an animation (or \"all\" of the character's set) from the part rig: field animations in all eight facings, battle animations in one side view (e for the party, w for mobs). Writes sprites <character>.<animation> tagged field_walk_s etc. Returns a frame strip to review and any problems. params {amplitude, bob, swing, stride} adjust the motion. Example: {\"documentId\":\"hero\",\"animation\":\"field_walk\"} or {\"documentId\":\"hero\",\"animation\":\"all\"}")]
    public CallToolResult Animate(string documentId, string animation, JsonElement? facings = null, JsonElement? @params = null) => Go("animate", A(("documentId", documentId), ("animation", animation), ("facings", facings), ("params", @params)));

    [McpServerTool(Name = "set_motion"), Description("Changes how an animation moves without redrawing: amplitude (all distances), bob (up-down body bounce), swing (arms), stride (legs); 1 is the shipped template. Rebuilds the animation if it is built. Example: {\"documentId\":\"hero\",\"animation\":\"field_walk\",\"params\":{\"stride\":1.5,\"bob\":1.5}} makes a heavier walk.")]
    public CallToolResult SetMotion(string documentId, string animation, JsonElement @params) => Go("set_motion", A(("documentId", documentId), ("animation", animation), ("params", @params)));

    [McpServerTool(Name = "adjust_pose"), Description("Moves parts in one frame of one facing: parts {name:{dx,dy,rotate}} (rotate in degrees about the part's joint). Stored as part of the motion, so rebuilds keep it. Example: {\"documentId\":\"hero\",\"animation\":\"battle_attack\",\"facing\":\"e\",\"frame\":2,\"parts\":{\"arm_near_left\":{\"dx\":5,\"rotate\":20}}}")]
    public CallToolResult AdjustPose(string documentId, string animation, string facing, int frame, JsonElement parts) => Go("adjust_pose", A(("documentId", documentId), ("animation", animation), ("facing", facing), ("frame", frame), ("parts", parts)));

    [McpServerTool(Name = "set_timing"), Description("Sets the milliseconds of every frame of an animation (one value per frame, all facings). Example: {\"documentId\":\"hero\",\"animation\":\"battle_attack\",\"ms\":[140,100,60,200,100]}")]
    public CallToolResult SetTiming(string documentId, string animation, JsonElement ms) => Go("set_timing", A(("documentId", documentId), ("animation", animation), ("ms", ms)));

    [McpServerTool(Name = "preview_animation", ReadOnly = true), Description("You cannot watch playback, so this returns a frame strip per facing and an onion-skin image (previous frame red, next blue under the current one). Example: {\"documentId\":\"hero\",\"animation\":\"field_walk\",\"facings\":[\"s\",\"e\"],\"frame\":1}")]
    public CallToolResult PreviewAnimation(string documentId, string animation, JsonElement? facings = null, int? frame = null) => Go("preview_animation", A(("documentId", documentId), ("animation", animation), ("facings", facings), ("frame", frame)));

    [McpServerTool(Name = "check_animation", ReadOnly = true), Description("Measures problems in an animation, with facing and frame numbers: loop_jump (first and last frame differ too much), foot_slide, holes between parts, stray_pixels, new_colours, leaves_frame, frame_count. Example: {\"documentId\":\"hero\",\"animation\":\"field_walk\"}")]
    public CallToolResult CheckAnimation(string documentId, string animation, JsonElement? facings = null) => Go("check_animation", A(("documentId", documentId), ("animation", animation), ("facings", facings)));

    [McpServerTool(Name = "set_generation_rules"), Description("Sets how random characters of a kind are made (saved in characters.json and published in the pack): bodies {male:1,female:1}, slots {hair:[{id:\"short_hair\",weight:1},{id:null,weight:0.2}]} and swatches {hair:[\"auburn\",\"black\"]}. Swatch colours are defined in swatches {hair:{auburn:[4 hex dark to light]}}. The same seed always gives the same character, in the app and in Phaser. Example: {\"kind\":\"townsfolk\",\"rules\":{\"bodies\":{\"male\":1,\"female\":1},\"slots\":{\"hair\":[{\"id\":\"short_hair\",\"weight\":1}]},\"swatches\":{\"hair\":[\"auburn\"]}},\"swatches\":{\"hair\":{\"auburn\":[\"#3b2216\",\"#6b3d22\",\"#96592c\",\"#c4813f\"]}}}")]
    public CallToolResult SetGenerationRules([Description("player|woman|townsfolk|mob")] string kind, JsonElement rules, JsonElement? swatches = null) => Go("set_generation_rules", A(("kind", kind), ("rules", rules), ("swatches", swatches)));

    [McpServerTool(Name = "preview_random_characters", ReadOnly = true), Description("Shows a crowd of random characters of a kind so bad combinations show up: seeds seed, seed+1 ... with their specs. Needs generation rules. Example: {\"kind\":\"townsfolk\",\"count\":16,\"seed\":1}")]
    public CallToolResult PreviewRandomCharacters([Description("player|woman|townsfolk|mob")] string kind, int count, long? seed = null) => Go("preview_random_characters", A(("kind", kind), ("count", count), ("seed", seed.HasValue ? (double?)seed.Value : null)));

    [McpServerTool(Name = "set_expression"), Description("Sets a character's default portrait expression (neutral, happy, sad, angry, surprised, embarrassed) and shows the portrait. In the game the face is swapped by changing the portrait's frame to the expression name. Example: {\"documentId\":\"hero\",\"expression\":\"happy\"}")]
    public CallToolResult SetExpression(string documentId, [Description("neutral|happy|sad|angry|surprised|embarrassed")] string expression) => Go("set_expression", A(("documentId", documentId), ("expression", expression)));

    [McpServerTool(Name = "preview_portrait", ReadOnly = true), Description("Draws a layered 96x96 portrait for a spec {body, items:{hair,outfit,accessory piece ids}, swatches:{hair,skin,main swatch names}}: back hair, body bust, outfit, the face for the expression, hair, accessories. Without an expression all six are shown. Pieces need portrait art (paint it with draw on documentId \"piece:<id>:portrait\"; the starter short_hair and tunic have it). Example: {\"spec\":{\"body\":\"female\",\"items\":{\"hair\":\"short_hair\"}},\"expression\":\"happy\"}")]
    public CallToolResult PreviewPortrait(JsonElement spec, string? expression = null) => Go("preview_portrait", A(("spec", spec), ("expression", expression)));
}
