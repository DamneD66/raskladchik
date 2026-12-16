import random, re, gzip
random.seed(1)
def dic(n):
    return [l.split()[0] for l in gzip.open(f'/home/claude/build/{n}.dic.gz','rt',encoding='utf-8') if not l.startswith('#')]
for n in ('ru','en'):
    w=[x for x in dic(n) if len(x)>=2]
    # взвешенно: часть частых, часть редких
    s=random.sample(w[:5000],1500)+random.sample(w[5000:50000],1500)+random.sample(w[50000:],1000)
    open(f'/home/claude/build/t_{n}_dict.txt','w').write('\n'.join(s))
rx={'ru':re.compile(r'^[а-яё]{3,}$'),'en':re.compile(r'^[a-z]{3,}$')}
for n in ('ru','en'):
    dset=set(dic(n)); out=[]
    for i,line in enumerate(open(f'/home/claude/data/{n}_full.txt',encoding='utf-8')):
        if i<400000: continue
        w=line.split()[0].lower()
        if rx[n].match(w) and w not in dset: out.append(w)
        if len(out)>200000: break
    open(f'/home/claude/build/t_{n}_rare.txt','w').write('\n'.join(random.sample(out,3000)))
code="npm git ssh http https www xyz qwerty asdf lol omg btw wtf ctrl alt usb pdf jpg json html css sql api url cpp printf std int bool str len def func const var let async await kubectl nginx linux ubuntu docker github admin login passwd xD Hmm brb idk imho afaik gg wp nvm sudo chmod grep awk sed tmp src lib bin usr etc dev img btn div span href jquery nodejs webpack eslint tsconfig dockerfile yaml toml utf ascii unicode localhost getId setValue onClick useState className innerHTML userId fmt println Println golang rustc cargo pip venv numpy pandas matplotlib sklearn torch cuda xcode iOS macOS iPhone Wi-Fi wifi gmail youtube tiktok vk telegram whatsapp zoom skype msg pls thx ok okay kk yep nope hmm uhh aww lmao rofl ffs smh tbh fyi asap eta faq diy wysiwyg regex sqlite postgres mysql mongodb redis kafka grpc rpc tcp udp dns ip vpn lan wan ssd hdd cpu gpu ram rom bios uefi ntfs exe dll msi bat cmd powershell bash zsh vim emacs nano vscode intellij pycharm qt gtk"
open('/home/claude/build/t_code.txt','w').write('\n'.join(code.split()))
