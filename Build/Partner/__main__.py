"""Installed as a deterministic Python zip application by Enroll.ps1."""
from pathlib import Path
import sys
import traceback
from pipeline import Desk, Busy
from shared import store, utc


def main():
    if len(sys.argv)!=2 or sys.argv[1] not in {'startup','manual','review','feature'}:
        return 64
    mode=sys.argv[1]
    home=Path(sys.argv[0]).resolve().parent
    try:
        desk=Desk(home)
        if mode=='review':
            from review import Window
            Window(desk).root.mainloop()
        else:
            desk.check(mode, print if sys.stdout and mode=='feature' else None)
        return 0
    except Busy:
        return 0
    except Exception as exc:
        # Only a public action summary is exposed to the tray. Keep developer traces here.
        details=traceback.format_exc()
        store(home/'Last error.log',(utc()+'\n'+details).encode('utf-8'))
        if sys.stderr:
            print(details,file=sys.stderr)
        return 1


if __name__=='__main__':
    sys.exit(main())
