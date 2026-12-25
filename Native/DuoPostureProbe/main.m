#import <UIKit/UIKit.h>
#import "DuoPostureCore.h"

@interface ProbeView : UIView
@end
@implementation ProbeView
- (void)drawRect:(CGRect)rect
{
    DuoPostureSnapshot s = DuoPostureCoreRead(self);
    CGContextRef c = UIGraphicsGetCurrentContext();
    if (s.hasDivision) { CGContextSetFillColorWithColor(c, [UIColor colorWithRed:1 green:.25 blue:.1 alpha:.45].CGColor); CGContextFillRect(c, CGRectMake(s.division.x / self.window.screen.scale, self.bounds.size.height - (s.division.y + s.division.height) / self.window.screen.scale, s.division.width / self.window.screen.scale, s.division.height / self.window.screen.scale)); }
    if (s.hasOcclusion) { CGContextSetFillColorWithColor(c, [UIColor colorWithRed:.2 green:.5 blue:1 alpha:.7].CGColor); CGContextFillRect(c, CGRectMake(s.occlusion.x / self.window.screen.scale, self.bounds.size.height - (s.occlusion.y + s.occlusion.height) / self.window.screen.scale, s.occlusion.width / self.window.screen.scale, s.occlusion.height / self.window.screen.scale)); }
}
@end

@interface AppDelegate : UIResponder <UIApplicationDelegate>
@property(nonatomic,strong) UIWindow *window;
@end
@implementation AppDelegate
- (BOOL)application:(UIApplication *)application didFinishLaunchingWithOptions:(NSDictionary *)options
{
    self.window = [[UIWindow alloc] initWithFrame:UIScreen.mainScreen.bounds];
    ProbeView *view = [[ProbeView alloc] initWithFrame:self.window.bounds];
    view.backgroundColor = UIColor.blackColor;
    UILabel *label = [[UILabel alloc] initWithFrame:CGRectMake(20, 50, self.window.bounds.size.width - 40, 90)];
    label.textColor = UIColor.whiteColor; label.numberOfLines = 0; label.tag = 7;
    [view addSubview:label]; self.window.rootViewController = [UIViewController new]; self.window.rootViewController.view = view;
    [NSTimer scheduledTimerWithTimeInterval:.25 repeats:YES block:^(__unused NSTimer *timer) {
        DuoPostureSnapshot s = DuoPostureCoreRead(view);
        label.text = [NSString stringWithFormat:@"hinge %d  angle %.1f°\nthermal %d  division %d  camera %d", s.hingeStatus, s.hingeAngle, s.thermalState, s.hasDivision, s.hasOcclusion];
        [view setNeedsDisplay];
    }];
    [self.window makeKeyAndVisible]; return YES;
}
@end
int main(int argc, char *argv[]) { @autoreleasepool { return UIApplicationMain(argc, argv, nil, NSStringFromClass(AppDelegate.class)); } }
