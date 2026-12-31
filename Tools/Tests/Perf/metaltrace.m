// Records when Metal hands out, renders and shows each drawable of a player it
// is inserted into (DYLD_INSERT_LIBRARIES). perf.py does that when
// HELIOPAUSE_PERF_METAL=1. All times are seconds of the host clock, which
// FrameTiming.frameStartTimestamp and Metal's own GPU and presented times share.
#import <AppKit/AppKit.h>
#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>
#import <CoreVideo/CoreVideo.h>
#import <objc/runtime.h>
#import <pthread.h>
#import <stdatomic.h>
#import <dlfcn.h>
#import <mach/mach.h>

enum { Limit = 1 << 20 };
typedef struct { char kind; uint64_t id, thread; double a, b, c, d; void *caller; } Row;
static Row *rows;
static atomic_uint used;
static atomic_ullong buffers;
static _Thread_local bool drawing;
static _Thread_local bool traceMain;
static thread_t mainThread;

static Row *add(char kind, uint64_t id, double a, double b) {
    if (kind == 'M' || kind == 'D' || kind == 'B') drawing = true;
    unsigned i = atomic_fetch_add(&used, 1);
    if (i >= Limit) return NULL;
    uint64_t thread = 0;
    pthread_threadid_np(NULL, &thread);
    rows[i] = (Row){kind, id, thread, a, b, 0, 0};
    return rows + i;
}

static void replace(Class type, SEL name, id (^make)(IMP old)) {
    Method method = class_getInstanceMethod(type, name);
    if (!method) { NSLog(@"metaltrace: %@ has no %@", type, NSStringFromSelector(name)); return; }
    // Add to the class itself, so that an inherited method keeps its other users.
    IMP fresh = imp_implementationWithBlock(make(method_getImplementation(method)));
    if (!class_addMethod(type, name, fresh, method_getTypeEncoding(method))) method_setImplementation(method, fresh);
}

// D drawable: asked, received, presented. P present call. H its presented
// handler: called, presented. M main thread. B command buffer:
// commit, GPU start, GPU end, completed. S main or drawing thread wait (4 ms to 2 s,
// 0.1 ms minimum on main with HELIOPAUSE_PERF_MAIN set).
// T own thread that woke late. V display link: callback, its display time.
static void hookDrawable(Class type) {
    replace(type, @selector(present), ^id(IMP old) {
        return ^(id<CAMetalDrawable> self) {
            add('P', self.drawableID, CACurrentMediaTime(), 1);
            ((void (*)(id, SEL))old)(self, @selector(present));
        };
    });
    replace(type, @selector(presentAtTime:), ^id(IMP old) {
        return ^(id<CAMetalDrawable> self, CFTimeInterval when) {
            add('P', self.drawableID, CACurrentMediaTime(), when);
            ((void (*)(id, SEL, CFTimeInterval))old)(self, @selector(presentAtTime:), when);
        };
    });
    replace(type, @selector(presentAfterMinimumDuration:), ^id(IMP old) {
        return ^(id<CAMetalDrawable> self, CFTimeInterval least) {
            add('P', self.drawableID, CACurrentMediaTime(), least);
            ((void (*)(id, SEL, CFTimeInterval))old)(self, @selector(presentAfterMinimumDuration:), least);
        };
    });
}

static void hook(void) {
    // AppKit clips a window to its display. Pretend a screen that holds the size asked for.
    for (NSString *key in @[@"frame", @"visibleFrame"]) {
        SEL which = NSSelectorFromString(key);
        replace([NSScreen class], which, ^id(IMP old) {
            return ^NSRect(NSScreen *screen) {
                NSRect r = ((NSRect (*)(id, SEL))old)(screen, which);
                r.size = NSMakeSize(MAX(3840, r.size.width), MAX(2600, r.size.height));
                return r;
            };
        });
    }
    replace([NSWindow class], @selector(constrainFrameRect:toScreen:), ^id(IMP old) {
        return ^NSRect(id window, NSRect asked, id screen) { return asked; };
    });
    id<MTLDevice> device = MTLCreateSystemDefaultDevice();
    Class buffer = [[[device newCommandQueue] commandBuffer] class];
    replace([CAMetalLayer class], @selector(nextDrawable), ^id(IMP old) {
        return ^id(CAMetalLayer *layer) {
            double asked = CACurrentMediaTime();
            id<CAMetalDrawable> got = ((id (*)(id, SEL))old)(layer, @selector(nextDrawable));
            Row *row = add('D', got ? got.drawableID : 0, asked, CACurrentMediaTime());
            if (row) row->d = layer.maximumDrawableCount * 10 + layer.displaySyncEnabled;
            static dispatch_once_t once;
            if (got) dispatch_once(&once, ^{ hookDrawable([got class]); });
            uint64_t number = got.drawableID;
            [got addPresentedHandler:^(id<MTLDrawable> shown) {
                // The time is 0 when the system does not know it. The call itself comes just after.
                if (row) row->c = shown.presentedTime;
                add('H', number, CACurrentMediaTime(), shown.presentedTime);
            }];
            return got;
        };
    });
    replace(buffer, @selector(presentDrawable:), ^id(IMP old) {
        return ^(id self, id<MTLDrawable> drawable) {
            add('P', drawable.drawableID, CACurrentMediaTime(), 0);
            ((void (*)(id, SEL, id))old)(self, @selector(presentDrawable:), drawable);
        };
    });
    replace(buffer, @selector(commit), ^id(IMP old) {
        return ^(id<MTLCommandBuffer> self) {
            Row *row = add('B', atomic_fetch_add(&buffers, 1), CACurrentMediaTime(), 0);
            [self addCompletedHandler:^(id<MTLCommandBuffer> done) {
                if (row) { row->b = done.GPUStartTime; row->c = done.GPUEndTime; row->d = CACurrentMediaTime(); }
            }];
            ((void (*)(id, SEL))old)(self, @selector(commit));
        };
    });
}

// Filter signals before reading the clock. Collisions only admit extra rows.
// Join S and G by full semaphore address and overlapping time, never row order.
enum { Buckets = 4096 };
static atomic_uint waiting[Buckets];

static long waited(dispatch_semaphore_t signal, dispatch_time_t limit) {
    // Idle workers can fill the trace before the last view.
    if (!drawing) return dispatch_semaphore_wait(signal, limit);
    uintptr_t key = (uintptr_t)(__bridge void *)signal;
    atomic_uint *bucket = &waiting[(key >> 4) % Buckets];
    atomic_fetch_add(bucket, 1);
    double began = CACurrentMediaTime();
    long result = dispatch_semaphore_wait(signal, limit);
    double ended = CACurrentMediaTime();
    atomic_fetch_sub(bucket, 1);
    if (ended - began > (traceMain ? .0001 : .004) && ended - began < 2) {
        Row *row = add('S', key, began, ended);
        if (row) {
            row->c = result != 0; // Timed out
            row->caller = __builtin_return_address(0);
        }
    }
    return result;
}

static long signalled(dispatch_semaphore_t signal) {
    uintptr_t key = (uintptr_t)(__bridge void *)signal;
    if (!atomic_load(&waiting[(key >> 4) % Buckets])) return dispatch_semaphore_signal(signal);
    double began = CACurrentMediaTime();
    long result = dispatch_semaphore_signal(signal);
    Row *row = add('G', key, began, CACurrentMediaTime());
    if (row) {
        row->c = result != 0; // Woke a waiter, possibly another thread
        row->caller = __builtin_return_address(0);
    }
    return result;
}
__attribute__((used, section("__DATA,__interpose"))) static struct { const void *fresh, *old; }
    interposed[] = {
        {(const void *)waited, (const void *)dispatch_semaphore_wait},
        {(const void *)signalled, (const void *)dispatch_semaphore_signal}
    };

static CVReturn tick(CVDisplayLinkRef link, const CVTimeStamp *now, const CVTimeStamp *next, CVOptionFlags in, CVOptionFlags *out, void *context) {
    add('V', 0, CACurrentMediaTime(), next->hostTime / CVGetHostClockFrequency());
    return kCVReturnSuccess;
}

// Q samples M from the heartbeat thread. id is Mach run_state (0 on error),
// a,b bracket the sample, c,d are cumulative user and system CPU seconds.
// Read registers only while waiting. The thread may wake between the two calls.
static void sampleMain(double began) {
    thread_basic_info_data_t info;
    mach_msg_type_number_t count = THREAD_BASIC_INFO_COUNT;
    if (thread_info(mainThread, THREAD_BASIC_INFO, (thread_info_t)&info, &count) != KERN_SUCCESS) {
        add('Q', 0, began, CACurrentMediaTime());
        return;
    }
    void *pc = NULL;
#if defined(__arm64__)
    if (info.run_state == TH_STATE_WAITING) {
        arm_thread_state64_t state;
        count = ARM_THREAD_STATE64_COUNT;
        if (thread_get_state(mainThread, ARM_THREAD_STATE64, (thread_state_t)&state, &count) == KERN_SUCCESS)
            pc = (void *)arm_thread_state64_get_pc(state);
    }
#endif
    Row *row = add('Q', info.run_state, began, CACurrentMediaTime());
    if (row) {
        row->c = info.user_time.seconds + info.user_time.microseconds * 1e-6;
        row->d = info.system_time.seconds + info.system_time.microseconds * 1e-6;
        row->caller = pc;
    }
}

static void *beat(void *unused) {
    pthread_set_qos_class_self_np(QOS_CLASS_USER_INTERACTIVE, 0);
    for (double last = CACurrentMediaTime();;) {
        usleep(1000);
        double now = CACurrentMediaTime();
        if (now - last > .008) add('T', 0, last, now);
        if (mainThread) sampleMain(now);
        last = now;
    }
}

static void save(void) {
    FILE *file = fopen(getenv("HELIOPAUSE_PERF_METAL_OUT"), "w");
    if (!file) return;
    fprintf(file, "kind\tid\tthread\ta\tb\tc\td\tcaller\n");
    unsigned count = MIN(atomic_load(&used), Limit);
    for (unsigned i = 0; i < count; i++) {
        Row r = rows[i];
        fprintf(file, "%c\t%llu\t%llu\t%.6f\t%.6f\t%.6f\t%.6f\t", r.kind, r.id, r.thread, r.a, r.b, r.c, r.d);
        // Resolve after play so loader locks cannot delay the signalling thread.
        Dl_info info;
        if (r.caller && dladdr(r.caller, &info)) {
            fprintf(file, "%s+0x%lx", info.dli_fname, (uintptr_t)r.caller - (uintptr_t)info.dli_fbase);
            if (r.kind == 'Q' && info.dli_sname) fprintf(file, " %s", info.dli_sname);
        } else fputc('-', file);
        fputc('\n', file);
    }
    fclose(file);
}

__attribute__((constructor)) static void start(void) {
    if (!getenv("HELIOPAUSE_PERF_METAL_OUT")) return;
    rows = calloc(Limit, sizeof(Row));
    if (getenv("HELIOPAUSE_PERF_MAIN")) {
        traceMain = true;
        mainThread = pthread_mach_thread_np(pthread_self());
    }
    add('M', 0, CACurrentMediaTime(), 0);
    @autoreleasepool { hook(); }
    CVDisplayLinkRef link;
    if (CVDisplayLinkCreateWithActiveCGDisplays(&link) == kCVReturnSuccess) {
        CVDisplayLinkSetOutputCallback(link, tick, NULL);
        CVDisplayLinkStart(link);
    }
    pthread_t thread;
    pthread_create(&thread, NULL, beat, NULL);
    atexit(save);
}
