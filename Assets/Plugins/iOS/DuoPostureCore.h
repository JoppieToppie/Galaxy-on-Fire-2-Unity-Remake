#import <UIKit/UIKit.h>

typedef struct DuoPostureRect { float x, y, width, height; } DuoPostureRect;
typedef struct DuoPostureSnapshot {
    DuoPostureRect division;
    DuoPostureRect occlusion;
    int hasDivision;
    int hasOcclusion;
    int hingeStatus; // 0 closed, 1 partially open, 2 fully open
    float hingeAngle;
    int thermalState; // NSProcessInfoThermalState values: nominal .. critical
} DuoPostureSnapshot;

FOUNDATION_EXPORT DuoPostureSnapshot DuoPostureCoreRead(UIView *view);
