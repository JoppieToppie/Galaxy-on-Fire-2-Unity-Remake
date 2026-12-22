#import "DuoPostureCore.h"

static DuoPostureRect DuoRect(CGRect r, CGFloat scale, CGFloat height)
{
    // UIKit is top-left in points; Unity is bottom-left in pixels.
    return (DuoPostureRect){ (float)(r.origin.x * scale), (float)((height - CGRectGetMaxY(r)) * scale),
                             (float)(r.size.width * scale), (float)(r.size.height * scale) };
}

static DuoPostureSnapshot DuoEmpty(void)
{
    DuoPostureSnapshot s = { {0,0,0,0}, {0,0,0,0}, 0, 0, 2, 0, 0 };
    return s;
}

// The game polls the compact snapshot; this observer keeps UIKit's thermal notification alive for hosts that want to
// trigger their own redraw immediately. VERIFY on Xcode 27.3: notification name if Apple renames the thermal notification.
static void DuoInstallThermalObserver(void)
{
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        [[NSNotificationCenter defaultCenter] addObserverForName:NSProcessInfoThermalStateDidChangeNotification
                                                          object:[NSProcessInfo processInfo] queue:[NSOperationQueue mainQueue]
                                                      usingBlock:^(__unused NSNotification *note) {}];
    });
}

DuoPostureSnapshot DuoPostureCoreRead(UIView *view)
{
    DuoInstallThermalObserver();
    DuoPostureSnapshot result = DuoEmpty();
    if (view == nil) return result;
    result.thermalState = (int)[NSProcessInfo processInfo].thermalState;
    CGFloat scale = view.window.screen.scale;
    if (scale <= 0) scale = 1;
    CGFloat height = view.bounds.size.height;

#if __IPHONE_OS_VERSION_MAX_ALLOWED >= 270100
    if (@available(iOS 27.1, *))
    {
        // VERIFY on Xcode 27.3: selector, option spelling, and enum names for reserved regions.
        NSArray *divisions = [view reservedRegionsOfKind:UIViewReservedRegionKindDivision
                                                 options:UIViewReservedRegionOptionsIncludeInactive];
        NSArray *occlusions = [view reservedRegionsOfKind:UIViewReservedRegionKindOcclusion
                                                   options:UIViewReservedRegionOptionsIncludeInactive];
        if (divisions.count > 0) { result.division = DuoRect([divisions.firstObject frame], scale, height); result.hasDivision = 1; }
        if (occlusions.count > 0) { result.occlusion = DuoRect([occlusions.firstObject frame], scale, height); result.hasOcclusion = 1; }

        // VERIFY on Xcode 27.3: UIHingeInteraction property, status enum, angle property, and attachment API.
        UIHingeInteraction *hinge = view.hingeInteraction;
        if (hinge != nil)
        {
            result.hingeStatus = (int)hinge.status;
            result.hingeAngle = (float)hinge.angle;
        }
    }
#endif
    return result;
}
