#include "PopupFlow.h"

void RunFlow() {
    int yesCount = 0;
    if (show("stars") == YES) ++yesCount;
    if (show("gravity") == YES) ++yesCount;
    if (show("spaceFood") == YES) ++yesCount;
    if (show("moonWalk") == YES) ++yesCount;
    if (show("garden") == YES) ++yesCount;

    if (yesCount >= 3) {
        show("moonCrew");
    } else {
        show("missionControl");
    }
}
