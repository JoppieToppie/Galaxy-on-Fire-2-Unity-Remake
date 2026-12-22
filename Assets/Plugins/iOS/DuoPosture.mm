#import <UIKit/UIKit.h>
#import "DuoPostureCore.h"

static UIView *DuoUnityView(void)
{
    for (UIScene *scene in [UIApplication sharedApplication].connectedScenes)
    {
        if (![scene isKindOfClass:[UIWindowScene class]]) continue;
        for (UIWindow *window in ((UIWindowScene *)scene).windows)
            if (window.isKeyWindow) return window.rootViewController.view;
    }
    return nil;
}

extern "C" DuoPostureSnapshot GoF2DuoPosture_Read(void)
{
    return DuoPostureCoreRead(DuoUnityView());
}
