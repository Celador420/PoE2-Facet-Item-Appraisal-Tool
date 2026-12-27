"""Local release review. Only the explicit publish button reaches the authenticated client."""
import ctypes
import os
import queue
import threading
import tkinter as tk
from tkinter import messagebox

import release
from shared import load, sha

BG='#101923'
SURFACE='#1a2938'
TEAL='#62e1ce'
TEXT='#edf5fa'
MUTED='#adbfce'
AMBER='#ffcc83'


class Window:
    def __init__(self,desk,hidden=False):
        self.desk=desk
        self.hidden=hidden
        self.events=queue.Queue()
        self.saving=False
        self.model=None
        try:
            ctypes.windll.shcore.SetProcessDpiAwareness(1)
        except (AttributeError,OSError):
            pass
        w=self.root=tk.Tk()
        w.withdraw()
        w.configure(bg=BG)
        w.title('Facet · Release review')
        w.protocol('WM_DELETE_WINDOW',self.close)
        try:
            w.iconbitmap(default=str(desk.repo/'Data/Facet.ico'))
        except tk.TclError:
            pass
        self.scale=max(1,w.winfo_fpixels('1i')/96)
        self.s=lambda n:round(n*self.scale)
        w.minsize(self.s(530),self.s(375))
        self.main=tk.Frame(w,bg=BG,padx=self.s(24),pady=self.s(20))
        self.main.pack(expand=True,fill='both')
        self.bar=tk.Frame(w,bg=BG,padx=self.s(24),pady=self.s(16))
        self.bar.pack(fill='x',side='bottom')
        self.refresh()
        w.update_idletasks()
        width=max(w.winfo_reqwidth(),self.s(606))
        height=max(w.winfo_reqheight(),self.s(402))
        w.geometry(f'{width}x{height}+{max(0,(w.winfo_screenwidth()-width)//2)}+{max(0,(w.winfo_screenheight()-height)//2-24)}')
        if not hidden:
            w.deiconify()

    def text(self,parent,text,size=10,color=TEXT,bold=False,margin=(0,0),**opts):
        label=tk.Label(parent,text=text,fg=color,bg=parent.cget('bg'),justify='left',
                       anchor='w',font=('Segoe UI',size,'bold' if bold else 'normal'),borderwidth=0,
                       wraplength=self.s(533),**opts)
        label.pack(fill='x',pady=tuple(self.s(x) for x in margin))
        return label

    def action(self,text,fn,primary=False,left=False):
        btn=tk.Button(self.bar,text=text,command=fn,font=('Segoe UI',10,'bold'),cursor='hand2',
                      bg=TEAL if primary else SURFACE,fg=BG if primary else TEXT,relief='flat',
                      activebackground='#a4f6e8',activeforeground=BG,bd=0,
                      padx=self.s(14),pady=self.s(8))
        btn.pack(side='left' if left else 'right',padx=(0 if left else self.s(8),0))
        return btn

    def details(self):
        try:
            if self.job and self.job.is_dir():
                os.startfile(str(self.job))
        except OSError as exc:
            messagebox.showerror('Cannot open the test folder',str(exc),parent=self.root)

    def run(self,fn):
        if self.saving or self.hidden:
            return
        self.saving=True
        for widget in self.bar.winfo_children():
            widget.configure(state='disabled')
        self.progress.configure(text='Checking the release files…')
        def work():
            try:
                fn(lambda t:self.events.put(('progress',t)))
                self.events.put(('done',''))
            except Exception as exc:
                self.events.put(('error',str(exc)[:600]))
        threading.Thread(target=work,daemon=False).start()

    def close(self):
        if not self.saving:
            self.root.destroy()

    def publish(self):
        if self.hidden or self.saving or not self.approved:
            return
        token=self.approved
        # Confirmation is deliberately local and tied to the exact reviewed draft.
        self.run(lambda show:release.owner_approved(self.desk,token,show))

    def refresh(self):
        try:
            while True:
                mode,msg=self.events.get_nowait()
                if mode=='progress':
                    self.progress.configure(text=msg)
                else:
                    self.saving=False
                    self.model=None
                    if mode=='error' and not self.hidden:
                        messagebox.showerror('Release stopped',msg,parent=self.root)
        except queue.Empty:
            pass
        if not self.saving:
            try:
                state=load(self.desk.status) if self.desk.status.exists() else {}
                ready=self.desk.receipt()
            except Exception as exc:
                state=dict(state='blocked',message=str(exc)[:250])
                ready=None
            if (state,ready)!=self.model:
                self.model=(state,ready)
                self.draw(state,ready)
        self.root.after(1200,self.refresh)

    def draw(self, state, ready):
        for box in (self.main,self.bar):
            for w in box.winfo_children():
                w.destroy()
        self.job=None
        self.approved=None
        self.text(self.main,'◆   FACET    /    RELEASE REVIEW',10,TEAL,True)
        panel=lambda:tk.Frame(self.main,bg=SURFACE,padx=self.s(15),pady=self.s(12))
        if ready:
            self.job,plan=ready
            self.approved=sha(self.job/'Draft.json')
            self.text(self.main,'Facet '+plan['version']+'   +   Sidekick '+plan['sidekick'],18,TEXT,True,(9,4))
            self.text(self.main,'Ready for your approval   ·   Windows x64   ·   From Facet '+plan['previous'],10,TEAL,False,(0,11))
            box=panel()
            box.pack(fill='x')
            self.text(box,'Passed',10,TEAL,True)
            self.text(box,'Source and package checks, item comparisons, manual search, clean install, upgrade and interrupted update recovery.',10,TEXT,False,(3,4))
            info=load(self.job/'Provenance.json')['catalogue']
            self.text(box,f"{info['scanned']} exact unique searches   ·   {info['supplemented']} supplied by Facet",10,TEXT)
            if info['unconfirmed']:
                self.text(box,f"{len(info['unconfirmed'])} unconfirmed entries skipped. See Provenance.json.",9,AMBER)
            size=next(v['size'] for n,v in plan['assets'].items() if n.endswith('.exe'))
            self.text(box,f"4 release files   ·   Setup {size/1048576:.1f} MiB   ·   Commit {plan['commit'][:10]}",9,MUTED)
            body=plan['body']
            changes=body.partition('### What changed\n\n')[2]
            summary=(changes.split('\n\n')[0] if changes else body.split('\n\n')[1]).replace('**','')
            self.text(self.main,summary,10,TEXT,False,(13,7))
            self.text(self.main,'Approval publishes this source, version tag and four verified files to the public Facet repository on GitHub.',10,MUTED)
            pending=state.get('state') in ('publishing','blocked')
            self.progress=self.text(self.main,state.get('message','')[:225] if pending else
                                    'Closing this window keeps the draft for later.',9,AMBER if pending else MUTED,False,(7,0))
            self.action('Review files',self.details,left=True)
            self.action('Approve and publish '+plan['version'],self.publish,True)
            self.action('Later',self.close)
        else:
            status=state.get('state','')
            titles={'published':'Release published','blocked':'Check stopped','building':'Checking Sidekick',
                    'current':'Sidekick is current','publishing':'Publishing release'}
            self.text(self.main,titles.get(status,'Sidekick updates'),18,TEXT,True,(12,9))
            box=panel()
            box.pack(fill='x')
            self.text(box,state.get('message','Check the official Windows version and prepare an update if one is available.')[:320],
                      11,AMBER if status=='blocked' else TEXT)
            if 'time' in state:
                self.text(box,'Last update   '+state['time'][:19].replace('T',' ')+' UTC',9,MUTED,False,(8,0))
            self.text(self.main,'New stable releases are built and tested separately. Nothing is published until you approve the tested pair.',10,MUTED,False,(15,6))
            self.progress=self.text(self.main,'',9,TEAL)
            if state.get('job') and len(state['job'])==12 and state['job'].isalnum():
                self.job=self.desk.workspace/state['job']
                self.action('Review files',self.details,left=True)
            self.action('Check now',lambda:self.run(lambda show:self.desk.check('manual',show)),True)
            self.action('Close',self.close)
        if not self.hidden and self.root.winfo_ismapped():
            self.root.update_idletasks()
            self.root.geometry(f'{max(self.root.winfo_width(),self.root.winfo_reqwidth())}x{self.root.winfo_reqheight()}')
