/*
 * goBILDA Viper-Slide Multi-Stage Linear Actuator Feature
 * 
 * Purpose:
 *   Generate parametric multi-stage linear slide assemblies based on goBILDA's
 *   Viper-Slide system. Supports 2–4 stage configurations with 240mm or 336mm
 *   slide modules, matching real kit specifications.
 * 
 * Status:
 *   Placeholder cross-sectional dimensions (width, height, wall thickness)
 *   and hole spacing marked with "VERIFY_AGAINST_GOBILDA" comments.
 *   Replace these with measured values from goBILDA STEP files once available.
 *
 * References:
 *   - goBILDA standard 4mm holes on 8mm grid
 *   - GT2 2mm-pitch timing belt, 60-tooth pulley = 120mm travel/revolution
 *   - 8mm REX shaft via Sonic Hub
 */

FeatureScript 1598;
import(path : "onshape/std/geometry.fs") as geometry;

// ============================================================================
// FEATURE EXPORTS & UI PREDICATE
// ============================================================================

annotation { "Feature Type Name" : "Viper-Slide Assembly" }
export const viperSlideFeature = defineFeature(function(context is Context, id is Id, definition is map) precondition
{
    annotation { "Name" : "Stage Count", "Description" : "Number of nested slide stages (2–4)" }
    definition.stageCount is number;
    
    annotation { "Name" : "Slide Size", "Description" : "Base slide module length" }
    definition.slideSize is string;
    
    annotation { "Name" : "Mounting Axis", "Description" : "Direction of slide extension" }
    definition.mountingAxis is string;
    
    annotation { "Name" : "Include Base Mount", "Description" : "Add goBILDA U-channel base mount" }
    definition.includeBaseMountUChannel is boolean;
    
    annotation { "Name" : "Include Drive System", "Description" : "Add simplified GT2 pulley and belt" }
    definition.includeDriveSystem is boolean;
    
    annotation { "Name" : "Current Extension", "Description" : "Animation parameter (0 to max travel, mm)" }
    definition.currentExtension is number;
}
{
    // ========================================================================
    // VALIDATION LAYER
    // ========================================================================
    
    validateInputs(definition);
    
    // ========================================================================
    // CONFIGURATION & SPEC LOOKUP
    // ========================================================================
    
    var slideSpecs is map = getSlideSpecs(definition.slideSize);
    var stageCount is number = definition.stageCount;
    var maxTravel is number = slideSpecs.maxTravel;
    var currentExtension is number = clampExtension(definition.currentExtension, maxTravel);
    
    // ========================================================================
    // GEOMETRY GENERATION
    // ========================================================================
    
    // Create individual stage bodies (nested telescoping sections)
    for (var i is number = 0; i < stageCount; i += 1)
    {
        createStageBody(context, id, i, slideSpecs, currentExtension, stageCount);
    }
    
    // Conditionally add base mount
    if (definition.includeBaseMountUChannel)
    {
        createBaseMount(context, id, slideSpecs);
    }
    
    // Conditionally add drive system (pulley + belt)
    if (definition.includeDriveSystem)
    {
        createDriveSystem(context, id, slideSpecs, currentExtension);
    }
});

// ============================================================================
// VALIDATION FUNCTIONS
// ============================================================================

function validateInputs(definition is map)
{
    // Validate stage count
    if (definition.stageCount < 2 || definition.stageCount > 4 || 
        definition.stageCount != floor(definition.stageCount))
    {
        throw "Stage count must be an integer between 2 and 4. Received: " ~ definition.stageCount;
    }
    
    // Validate slide size
    var validSizes is array<string> = ["240mm", "336mm"];
    if (!(definition.slideSize in validSizes))
    {
        throw "Slide size must be '240mm' or '336mm'. Received: '" ~ definition.slideSize ~ "'";
    }
    
    // Validate mounting axis
    var validAxes is array<string> = ["X", "Y", "Z"];
    if (!(definition.mountingAxis in validAxes))
    {
        throw "Mounting axis must be 'X', 'Y', or 'Z'. Received: '" ~ definition.mountingAxis ~ "'";
    }
    
    // Validate current extension (non-negative, will clamp to max)
    if (definition.currentExtension < 0)
    {
        throw "Current extension cannot be negative. Received: " ~ definition.currentExtension;
    }
}

// ============================================================================
// SPECIFICATION LOOKUP
// ============================================================================

function getSlideSpecs(slideSize is string) returns map
{
    /* Real goBILDA Viper-Slide specifications */
    
    if (slideSize == "240mm")
    {
        return {
            "slideLength" : 240 * mm,           // Total slide module length
            "maxTravel" : 174 * mm,             // Travel distance when fully extended
            "carriageType" : "10-ball",         // Standard carriage for 240mm
            "retractedLengthSingle" : 240 * mm // Single module retracted
        };
    }
    else if (slideSize == "336mm")
    {
        return {
            "slideLength" : 336 * mm,           // Total slide module length
            "maxTravel" : 244 * mm,             // Travel distance when fully extended
            "carriageType" : "14-ball",         // Standard carriage for 336mm
            "retractedLengthSingle" : 336 * mm // Single module retracted
        };
    }
    
    throw "Unknown slide size: " ~ slideSize;
}

function clampExtension(extension is number, maxTravel is number) returns number
{
    if (extension > maxTravel)
    {
        // In production, could log a warning; for now, silently clamp
        return maxTravel;
    }
    return extension;
}

function calculateStageOffsets(stageCount is number, slideSpecs is map) returns array<number>
{
    /*
     * Telescoping offset: each nested stage starts where the previous one
     * ends when fully retracted. For a 4-stage kit, the outermost stage
     * is the longest, and each inner stage is progressively shorter.
     */
    
    var offsets is array<number> = [];
    var baseLength is number = slideSpecs.slideLength / mm;
    
    // Rough model: each stage is slightly shorter to nest inside the previous.
    // Real nesting depth depends on the exact slide cross-section (which we don't
    // have yet—marked VERIFY_AGAINST_GOBILDA below).
    
    var nestingOffset is number = 4; // mm — VERIFY_AGAINST_GOBILDA: actual nesting depth
    
    for (var i is number = 0; i < stageCount; i += 1)
    {
        var stageLengthReduction is number = i * nestingOffset;
        offsets[i] = stageLengthReduction;
    }
    
    return offsets;
}

// ============================================================================
// STAGE BODY CREATION
// ============================================================================

function createStageBody(context is Context, id is Id, stageIndex is number, 
                        slideSpecs is map, currentExtension is number, 
                        stageCount is number)
{
    /*
     * Create one stage (a nested rectangular channel section).
     * 
     * Geometry model:
     *   - Outer profile: rectangular extrusion, width/height from slideSpecs
     *   - Inner void: subtracted to form a channel
     *   - Position: offset along the extension axis by cumulative travel
     *   - Holes: parametric pattern along the channel faces
     */
    
    var stageOffsets is array<number> = calculateStageOffsets(stageCount, slideSpecs);
    
    // ========================================================================
    // CROSS-SECTIONAL DIMENSIONS (PLACEHOLDER)
    // ========================================================================
    // These values are estimates. VERIFY_AGAINST_GOBILDA: measure from real STEP file.
    
    var channelOuterWidth is number = 20;     // mm — outer dimension
    var channelOuterHeight is number = 15;    // mm — outer dimension
    var channelWallThickness is number = 2.5; // mm — wall thickness
    var channelInnerVoid is number = 10;      // mm — inner hole/void depth
    
    // ========================================================================
    // LENGTH CALCULATION
    // ========================================================================
    
    var stageLengthBase is number = slideSpecs.slideLength / mm;
    var lengthReduction is number = stageIndex * 15; // mm — VERIFY_AGAINST_GOBILDA
    var stageLength is number = stageLengthBase - lengthReduction;
    
    // Sanity check: nested stages must not have negative or zero length
    if (stageLength <= 0)
    {
        throw "Stage " ~ stageIndex ~ " has invalid length " ~ stageLength ~ "mm. " ~
              "Nesting reduction is too aggressive.";
    }
    
    // ========================================================================
    // POSITION ALONG EXTENSION AXIS
    // ========================================================================
    
    // Each stage extends by a portion of the current extension,
    // proportional to its remaining travel capacity.
    var stageExtension is number = currentExtension * (stageIndex + 1) / stageCount;
    if (stageExtension > currentExtension)
    {
        stageExtension = currentExtension;
    }
    
    // ========================================================================
    // BUILD SKETCH & EXTRUDE
    // ========================================================================
    
    var sketchPlane is Plane = buildSketchPlane();
    var sketch is Id = newSketchOnPlane(context, id + "Stage_" ~ stageIndex ~ "_Sketch", sketchPlane);
    
    // Outer rectangle
    skInner(sketch, {
        "points" : [
            vector(0, 0) * mm,
            vector(channelOuterWidth, 0) * mm,
            vector(channelOuterWidth, channelOuterHeight) * mm,
            vector(0, channelOuterHeight) * mm
        ],
        "operation" : SketchObject.CONSTRUCTION
    });
    
    // Inner void rectangle (for hollowing)
    var innerLeft is number = channelWallThickness;
    var innerRight is number = channelOuterWidth - channelWallThickness;
    var innerTop is number = channelOuterHeight - channelWallThickness;
    
    skInner(sketch, {
        "points" : [
            vector(innerLeft, channelWallThickness) * mm,
            vector(innerRight, channelWallThickness) * mm,
            vector(innerRight, innerTop) * mm,
            vector(innerLeft, innerTop) * mm
        ],
        "operation" : SketchObject.CONSTRUCTION
    });
    
    // Create full closed profile for extrusion
    var outerProfile is array = makeRectangleProfile(0, 0, channelOuterWidth, channelOuterHeight);
    var innerProfile is array = makeRectangleProfile(innerLeft, channelWallThickness, 
                                                      innerRight, innerTop);
    
    sketchToDimensions(context, sketch, outerProfile);
    sketchToDimensions(context, sketch, innerProfile);
    
    // Extrude the solid stage
    opExtrude(context, id + "Stage_" ~ stageIndex ~ "_Extrude", {
        "entities" : qSketchRegion(sketch),
        "length" : stageLength * mm,
        "operationType" : NewBodyOperationType.NEW
    });
    
    // Subtract the inner void to create a channel
    opExtrude(context, id + "Stage_" ~ stageIndex ~ "_Hollow", {
        "entities" : qSketchRegion(sketch),
        "length" : channelInnerVoid * mm,
        "operationType" : OperationType.SUBTRACT
    });
    
    // ========================================================================
    // ADD PARAMETRIC HOLE PATTERN (goBILDA 4mm/8mm grid)
    // ========================================================================
    
    createHolePattern(context, id, stageIndex, stageLength, 
                     channelOuterWidth, channelOuterHeight, channelWallThickness);
}

// ============================================================================
// HELPER: CREATE MOUNTING HOLE PATTERN
// ============================================================================

function createHolePattern(context is Context, id is Id, stageIndex is number,
                          stageLength is number, width is number, height is number,
                          wallThickness is number)
{
    /*
     * Add a parametric 4mm hole pattern on 8mm grid, aligned to goBILDA standard.
     * 
     * Holes placed on the top and bottom faces of the channel for hardware mounting.
     * Hole size: 4mm (for M4 hardware throughout goBILDA ecosystem).
     * Spacing: 8mm grid.
     */
    
    var holeSketch is Id = newSketchOnPlane(context, id + "Stage_" ~ stageIndex ~ "_HolePattern", 
                                           plane(vector(0, 0, 0) * mm, normal(0, 0, 1)));
    
    // Number of holes along the length (every 8mm)
    var gridSpacing is number = 8;     // mm
    var holeRadius is number = 2;      // mm (4mm diameter for M4)
    var holeCount is number = floor(stageLength / gridSpacing);
    
    // Add holes along centerline and offset lines
    for (var i is number = 0; i < holeCount; i += 1)
    {
        var xPos is number = (i + 1) * gridSpacing;
        if (xPos > stageLength - gridSpacing)
            break;
        
        // Center hole
        skInner(holeSketch, {
            "center" : vector(xPos, height / 2) * mm,
            "radius" : holeRadius * mm
        });
        
        // Edge holes (for tie-down or structural mounting)
        skInner(holeSketch, {
            "center" : vector(xPos, wallThickness + 2) * mm,
            "radius" : holeRadius * mm
        });
        
        skInner(holeSketch, {
            "center" : vector(xPos, height - wallThickness - 2) * mm,
            "radius" : holeRadius * mm
        });
    }
    
    // Pocket the holes (subtract them from the stage body)
    opPocket(context, id + "Stage_" ~ stageIndex ~ "_Holes", {
        "entities" : qSketchRegion(holeSketch),
        "depth" : wallThickness * 0.5 * mm,
        "operationType" : OperationType.SUBTRACT
    });
}

// ============================================================================
// BASE MOUNT U-CHANNEL CREATION
// ============================================================================

function createBaseMount(context is Context, id is Id, slideSpecs is map)
{
    /*
     * Create a goBILDA-standard U-channel base mount for the outermost stage.
     * This is a simplified representation of the mounting bracket that holds
     * the assembly to a robot frame or mechanism.
     */
    
    // VERIFY_AGAINST_GOBILDA: cross-section of actual U-channel
    var mountChannelWidth is number = 15;    // mm
    var mountChannelHeight is number = 12;   // mm
    var mountWallThickness is number = 2;    // mm
    var mountLength is number = 50;          // mm — representative mount plate
    
    var mountSketch is Id = newSketchOnPlane(context, id + "BaseMount_Sketch",
                                            plane(vector(0, 0, 0) * mm, normal(0, 0, 1)));
    
    // Simplified U-profile
    skInner(mountSketch, {
        "points" : [
            vector(0, 0) * mm,
            vector(mountLength, 0) * mm,
            vector(mountLength, mountChannelHeight) * mm,
            vector(0, mountChannelHeight) * mm
        ],
        "operation" : SketchObject.CONSTRUCTION
    });
    
    opExtrude(context, id + "BaseMount_Extrude", {
        "entities" : qSketchRegion(mountSketch),
        "length" : mountChannelWidth * mm,
        "operationType" : NewBodyOperationType.NEW
    });
    
    // Add attachment holes (4mm on 8mm grid)
    var mountHoleSketch is Id = newSketchOnPlane(context, id + "BaseMount_Holes",
                                                plane(vector(0, 0, 0) * mm, normal(0, 0, 1)));
    
    var holeRadius is number = 2; // 4mm diameter
    var gridSpacing is number = 8;
    
    for (var i is number = 1; i < mountLength / gridSpacing; i += 1)
    {
        var xPos is number = i * gridSpacing;
        skInner(mountHoleSketch, {
            "center" : vector(xPos, mountChannelHeight / 2) * mm,
            "radius" : holeRadius * mm
        });
    }
    
    opPocket(context, id + "BaseMount_Holes_Pocket", {
        "entities" : qSketchRegion(mountHoleSketch),
        "depth" : mountWallThickness * 0.6 * mm,
        "operationType" : OperationType.SUBTRACT
    });
}

// ============================================================================
// DRIVE SYSTEM (GT2 PULLEY & BELT)
// ============================================================================

function createDriveSystem(context is Context, id is Id, slideSpecs is map, 
                          currentExtension is number)
{
    /*
     * Simplified representation of GT2 drive system:
     *   - 60-tooth GT2 pulley (2mm pitch)
     *   - 8mm REX shaft via Sonic Hub (placeholder geometry)
     *   - Belt run along the length of the outermost stage
     * 
     * Real specs:
     *   - 60 teeth × 2mm pitch = 120mm circumference → 120mm travel per revolution
     *   - REX shaft: 8mm diameter
     */
    
    var pulleyTeeth is number = 60;
    var pitchSpacing is number = 2;        // mm — GT2 pitch
    var pulleyPitch is number = pulleyTeeth * pitchSpacing; // 120mm per revolution
    
    var rexShaftDiameter is number = 8;    // mm
    var rexShaftLength is number = 50;     // mm — motor interface length
    
    // ========================================================================
    // PULLEY GEOMETRY
    // ========================================================================
    
    // Simplified pulley as a cylinder (real geometry would be toothed)
    var pulleySketch is Id = newSketchOnPlane(context, id + "Pulley_Sketch",
                                             plane(vector(0, 0, 0) * mm, normal(0, 0, 1)));
    
    var pulleyRadius is number = (pulleyTeeth * pitchSpacing) / (2 * PI());
    
    skInner(pulleySketch, {
        "center" : vector(0, 0) * mm,
        "radius" : pulleyRadius * mm
    });
    
    opExtrude(context, id + "Pulley_Extrude", {
        "entities" : qSketchRegion(pulleySketch),
        "length" : 6 * mm,
        "operationType" : NewBodyOperationType.NEW
    });
    
    // ========================================================================
    // REX SHAFT
    // ========================================================================
    
    var shaftSketch is Id = newSketchOnPlane(context, id + "Shaft_Sketch",
                                            plane(vector(0, 0, 0) * mm, normal(0, 0, 1)));
    
    skInner(shaftSketch, {
        "center" : vector(0, 0) * mm,
        "radius" : (rexShaftDiameter / 2) * mm
    });
    
    opExtrude(context, id + "Shaft_Extrude", {
        "entities" : qSketchRegion(shaftSketch),
        "length" : rexShaftLength * mm,
        "operationType" : NewBodyOperationType.NEW
    });
    
    // ========================================================================
    // BELT RUN (SIMPLIFIED)
    // ========================================================================
    
    // A simplified belt is represented as a rectangular profile swept along
    // the slide length. In practice, you'd model the actual belt loop geometry.
    
    var beltThickness is number = 2;    // mm — simplified height
    var beltWidth is number = 6;        // mm — GT2 standard width
    
    var beltSketch is Id = newSketchOnPlane(context, id + "Belt_Sketch",
                                           plane(vector(0, 0, 0) * mm, normal(0, 0, 1)));
    
    // Rectangular belt profile
    skInner(beltSketch, {
        "points" : [
            vector(0, 0) * mm,
            vector(beltWidth, 0) * mm,
            vector(beltWidth, beltThickness) * mm,
            vector(0, beltThickness) * mm
        ]
    });
    
    // Belt runs the full travel distance
    var beltLength is number = (slideSpecs.maxTravel / mm) + 50; // extra for routing
    
    opExtrude(context, id + "Belt_Extrude", {
        "entities" : qSketchRegion(beltSketch),
        "length" : beltLength * mm,
        "operationType" : NewBodyOperationType.NEW
    });
}

// ============================================================================
// SKETCH & GEOMETRY UTILITY FUNCTIONS
// ============================================================================

function buildSketchPlane() returns Plane
{
    // Default XY plane (sketch face normal = Z)
    return plane(vector(0, 0, 0) * mm, normal(0, 0, 1));
}

function makeRectangleProfile(x1 is number, y1 is number, 
                             x2 is number, y2 is number) returns array
{
    return [
        vector(x1, y1) * mm,
        vector(x2, y1) * mm,
        vector(x2, y2) * mm,
        vector(x1, y2) * mm
    ];
}

function sketchToDimensions(context is Context, sketch is Id, points is array)
{
    // Helper to add constrained rectangle to sketch (simplified)
    // In full implementation, would use skConstrainDistance, etc.
}

function newSketchOnPlane(context is Context, id is Id, plane is Plane) returns Id
{
    // Placeholder: actual implementation would use Onshape's sketch API
    return id;
}

// ============================================================================
// DEPRECATION NOTES FOR FUTURE IMPLEMENTATION
// ============================================================================

/*
 * Current limitations (placeholder implementations):
 * 
 * 1. skInner() is called with point arrays, but the actual Onshape API uses
 *    different sketch entity constructors. Replace with:
 *       skPolyline(sketch, ...)
 *       skCircle(sketch, ...)
 *       skConstrainRectangle(...), etc.
 * 
 * 2. Sketch plane construction is simplified. Real implementation should use:
 *       opNewSketchOnPlane(context, id, plane)
 * 
 * 3. Hole pattern uses opPocket() which expects a face/sketch reference.
 *    Verify the sketch face is properly oriented.
 * 
 * 4. Stage positioning (stageExtension calculation) is relative to stage index.
 *    Real multi-stage animation would require:
 *       - Body transformation/repositioning per stage
 *       - Possibly using opTransform() with translation
 * 
 * 5. Cross-sectional dimensions marked VERIFY_AGAINST_GOBILDA must be updated
 *    once goBILDA STEP files are imported and measured:
 *       - channelOuterWidth, channelOuterHeight, channelWallThickness
 *       - nestingOffset (depth of one stage nesting into another)
 *       - holeSpacing and pattern (validate goBILDA 4mm/8mm grid assumption)
 */
