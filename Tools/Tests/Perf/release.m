// The Studio display is shorter than the player's window. Let AppKit keep
// the full content area. PerfRoute checks the resulting camera dimensions.
#import <AppKit/AppKit.h>
#import <objc/runtime.h>
#import <mach/mach.h>

__attribute__((constructor)) static void allowLargeWindow(void) {
    @autoreleasepool {
        for (NSString *name in @[@"frame", @"visibleFrame"]) {
            SEL sel = NSSelectorFromString(name);
            Method method = class_getInstanceMethod(NSScreen.class, sel);
            IMP original = method_getImplementation(method);
            method_setImplementation(method, imp_implementationWithBlock(^NSRect(NSScreen *screen) {
                NSRect r = ((NSRect(*)(id,SEL))original)(screen, sel);
                r.size.width = MAX(r.size.width, 3840);
                r.size.height = MAX(r.size.height, 2600);
                return r;
            }));
        }
        Method constrain = class_getInstanceMethod(NSWindow.class, @selector(constrainFrameRect:toScreen:));
        method_setImplementation(constrain, imp_implementationWithBlock(^NSRect(id window, NSRect rect, id screen) {
            return rect;
        }));
    }
}

uint64_t PerfResidentBytes(void) {
    mach_task_basic_info_data_t info;
    mach_msg_type_number_t count = MACH_TASK_BASIC_INFO_COUNT;
    return task_info(mach_task_self(), MACH_TASK_BASIC_INFO, (task_info_t)&info, &count) == KERN_SUCCESS
        ? info.resident_size : 0;
}
