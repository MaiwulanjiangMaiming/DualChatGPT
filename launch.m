#import <Foundation/Foundation.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

int main(int argc, char **argv) {
    @autoreleasepool {
        NSBundle *bundle = NSBundle.mainBundle;
        NSString *codexHome = [bundle objectForInfoDictionaryKey:@"DualCodexHome"];
        NSString *desktopData = [bundle objectForInfoDictionaryKey:@"DualCodexDesktopData"];
        NSString *runtime = [bundle pathForAuxiliaryExecutable:@"ChatGPT"];
        if (![codexHome isKindOfClass:NSString.class] || !codexHome.isAbsolutePath ||
            ![desktopData isKindOfClass:NSString.class] || !desktopData.isAbsolutePath ||
            [codexHome isEqualToString:desktopData] || runtime == nil) {
            fputs("DualChatGPT cannot find its profile or runtime.\n", stderr);
            return EXIT_FAILURE;
        }
        if (setenv("CODEX_HOME", codexHome.fileSystemRepresentation, 1) != 0 ||
            setenv("CODEX_ELECTRON_USER_DATA_PATH", desktopData.fileSystemRepresentation, 1) != 0 ||
            unsetenv("CODEX_DESKTOP_RELAUNCH_OPEN_EVENTS") != 0) {
            perror("DualChatGPT profile");
            return EXIT_FAILURE;
        }

        char *profileFlag = NULL;
        if (asprintf(&profileFlag, "--user-data-dir=%s", desktopData.fileSystemRepresentation) < 0) {
            return EXIT_FAILURE;
        }
        char **arguments = calloc((size_t)argc + 2, sizeof(*arguments));
        if (arguments == NULL) {
            free(profileFlag);
            return EXIT_FAILURE;
        }
        arguments[0] = (char *)runtime.fileSystemRepresentation;
        arguments[1] = profileFlag;
        for (int index = 1; index < argc; index++) {
            if (strcmp(argv[index], "--user-data-dir") == 0 ||
                strncmp(argv[index], "--user-data-dir=", sizeof("--user-data-dir=") - 1) == 0) {
                fputs("DualChatGPT uses its own fixed desktop profile.\n", stderr);
                return EXIT_FAILURE;
            }
            arguments[index + 1] = argv[index];
        }

        execv(arguments[0], arguments);
        perror("DualChatGPT runtime");
        return EXIT_FAILURE;
    }
}
