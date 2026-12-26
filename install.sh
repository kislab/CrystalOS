#!/bin/bash
# Crystal OS - USB creator. Start in the terminal:  curl -fsSL https://raw.githubusercontent.com/kislab/CrystalOS/main/install.sh | bash
# Finds out by itself where it runs: a Mac gets its own window, Windows (Git Bash, WSL) gets the PowerShell version.
# Works with bash 3.2, the version that comes with macOS.
SOURCE='https://github.com/kislab/CrystalOS/releases'
POWERSHELL='https://raw.githubusercontent.com/kislab/CrystalOS/main/install.ps1'
SMALLEST=14000000000
HOMEBREW='https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh'
LIMIT=4294967295

say(){ printf '%s\n' "$*"; }
# Text for JSON: names of drives come from outside.
clean(){ printf '%s' "$1" | tr -d '"\\\000-\037' | cut -c1-120; }
size_text(){ awk -v n="$1" 'BEGIN{split("Byte KB MB GB TB",u," ");i=1;while(n>=1000&&i<5){n/=1000;i++}s=sprintf((i==1||n>=100)?"%.0f":"%.1f",n);sub(/\./,",",s);print s" "u[i]}'; }
length_of(){ if [ -f "$1" ]; then wc -c < "$1" | tr -d ' '; else echo 0; fi; }

PAGE=0; STEP=0; DONE=0; TOTAL=0; DETAIL=''; ERROR=''; STICKS='null'; LATEST='Neueste Version wird gesucht …'; READY=false; REMOVED=false; STOPPING=false
ISO=''; EXTRA=''; TOOL=none; ORDERS=''; CURRENT=''; WORK=''
WINDOW=0; UI=''; JOB=''; MOUNTED=''; RUN=''; SEEN=0; FROM=0; BEGAN=0; TOLD=''

show(){
    local part whole
    part=$(awk -v d="$DONE" -v t="$TOTAL" 'BEGIN{p=t>0?d/t:0;if(p>1)p=1;printf "%.4f",p}')
    whole=$(awk -v own="${ISO:+1}" -v s="$STEP" -v p="$part" 'BEGIN{split("2 20 12 22 1 32 11",w," ");if(own)w[2]=0;for(i=1;i<=7;i++)a+=w[i];for(i=1;i<=s;i++)b+=w[i];printf "%.4f",(b+w[s+1]*p)/a}')
    if [ "$WINDOW" = 1 ]; then
        printf '{"page":%s,"sticks":%s,"latest":"%s","ready":%s,"step":%s,"part":%s,"whole":%s,"detail":"%s","error":"%s","iso":"%s","extra":%s,"tool":"%s","removed":%s,"stopping":%s}' \
            "$PAGE" "$STICKS" "$(clean "$LATEST")" "$READY" "$STEP" "$part" "$whole" "$(clean "$DETAIL")" "$(printf '%s' "$ERROR" | tr -d '"\\\000-\037' | cut -c1-400)" "$(clean "${ISO##*/}")" "$([ -n "$EXTRA" ] && echo true || echo false)" "$TOOL" "$REMOVED" "$STOPPING" > "$RUN/state.new" && mv "$RUN/state.new" "$RUN/state"
    elif [ "$PAGE" = 2 ]; then
        printf '\r\033[K%3d %%  %s' "$(awk -v w="$whole" 'BEGIN{printf "%d",w*100}')" "$DETAIL"
    fi
}
# Newest answer of the window, or nothing.
ANSWER=''
listen(){
    ANSWER=''; [ -f "$RUN/answer" ] || return 1
    local n rest; read -r n rest < "$RUN/answer" || return 1
    case "$n" in ''|*[!0-9]*) return 1;; esac
    [ "$n" -gt "$SEEN" ] || return 1
    SEEN=$n; ANSWER=$rest
}
fail(){ ERROR="$1"; note "FEHLER: $1"; return 1; }
# What happened and when, for the entry "Protokoll öffnen".
note(){ [ -d "$WORK" ] && printf '%s  %s\n' "$(date '+%d.%m.%Y %H:%M:%S')" "$1" >> "$WORK/Protokoll.txt"; }
open_log(){ [ -f "$WORK/Protokoll.txt" ] && open -e "$WORK/Protokoll.txt"; }
begin(){ STEP=$1; TOTAL=$2; DONE=$3; FROM=$3; BEGAN=$(date +%s); DETAIL="${4:-}"; show; }
rate(){
    local s=$(( $(date +%s) - BEGAN )); [ "$s" -ge 3 ] && [ "$DONE" -gt "$FROM" ] || return 0
    DETAIL=$(awk -v d=$((DONE-FROM)) -v l=$((TOTAL-DONE)) -v s="$s" 'BEGIN{v=d/s;m=int(l/v/60+.999);if(m<1)m=1;printf "%.1f MB/s  ·  noch etwa %d %s",v/1000000,m,m==1?"Minute":"Minuten"}' | sed 's/\./,/')
    [ -z "$CURRENT" ] || DETAIL="$CURRENT  ·  $DETAIL"
}
stopped(){
    if [ "$WINDOW" = 1 ]; then
        listen; case "$ANSWER" in log) open_log;; stop|close) STOPPING=true; show; return 0;; esac
        # The window is gone although nobody asked for it.
        kill -0 "$UI" 2>/dev/null || WINDOW=0
    fi
    return 1
}
# A job may have started programs of its own.
end_job(){ local kids; [ -n "$JOB" ] || return 0; kids=$(pgrep -P "$JOB"); kill "$JOB" $kids 2>/dev/null; wait "$JOB" 2>/dev/null; JOB=''; }
# Waits for the running job; $1 is a command that prints how many bytes are done.
follow(){
    while kill -0 "$JOB" 2>/dev/null; do
        if [ -n "$1" ]; then DONE=$($1); DONE=${DONE:-0}; [ "$STEP" = 3 ] || rate; fi
        show
        if stopped; then end_job; fail "Abgebrochen.$2"; return 1; fi
        sleep .5
    done
    wait "$JOB"; local code=$?; JOB=''; return $code
}

plist(){ /usr/libexec/PlistBuddy -c "Print :$2" "$1" 2>/dev/null; }
# External USB sticks and SD cards only, never the disk macOS runs from. One line each: disk|size|name|note
find_sticks(){
    local d f="$RUN/disk.plist" root store size name bus used names
    diskutil info -plist / > "$f" 2>/dev/null; root=$(plist "$f" ParentWholeDisk); store=$(plist "$f" APFSPhysicalStores:0:APFSPhysicalStore | sed 's/s[0-9]*$//')
    for d in $(diskutil list external physical 2>/dev/null | sed -n 's#^/dev/\(disk[0-9][0-9]*\).*#\1#p'); do
        [ "$d" = "$root" ] || [ "$d" = "$store" ] && continue
        diskutil info -plist "$d" > "$f" 2>/dev/null || continue
        [ "$(plist "$f" Internal)" = false ] && [ "$(plist "$f" WholeDisk)" = true ] && [ "$(plist "$f" WritableMedia)" != false ] || continue
        bus=$(plist "$f" BusProtocol); case "$bus" in USB|'Secure Digital') ;; *) continue;; esac
        size=$(plist "$f" TotalSize); case "$size" in ''|*[!0-9]*) continue;; esac; [ "$size" -ge $SMALLEST ] || continue
        name=$(clean "$(plist "$f" MediaName)" | tr -d '|' | sed 's/^ *//;s/ *$//')
        used=$(df -k 2>/dev/null | awk -v d="/dev/$d" 'index($1,d"s")==1||$1==d{u+=$3}END{printf "%.0f",u*1024}')
        names=$(mount | sed -n "s#^/dev/${d}s*[0-9]* on /Volumes/\(.*\) (.*#\1#p" | tr '\n|' ',/' | sed 's/,$//')
        printf '%s|%s|%s|%s\n' "$d" "$size" "${name:-USB-Stick}" "$(clean "${names:-Ohne Laufwerk}")$([ "${used:-0}" -gt 0 ] && printf '  ·  %s belegt' "$(size_text "$used")")"
    done
}
sticks_json(){
    local id size name note first=1; printf '['
    while IFS='|' read -r id size name note; do [ -n "$id" ] || continue; [ $first = 1 ] || printf ','; first=0
        printf '{"id":"%s","size":%s,"name":"%s","text":"%s","note":"%s"}' "$id" "$size" "$name" "$(size_text "$size")" "$note"
    done < "$RUN/sticks"; printf ']'
}

# Fields of a JSON object, or of every object in a list: one line each, separated by tabs.
json(){ osascript -l JavaScript -e 'function run(a){const j=JSON.parse(ObjC.unwrap($.NSString.stringWithContentsOfFileEncodingError(a[0],$.NSUTF8StringEncoding,null)));return (Array.isArray(j)?j:[j]).map(o=>a.slice(1).map(k=>String(o[k]).replace(/\s+/g," ")).join("\t")).join("\n")}' "$@"; }
manifest(){
    curl -fsSL --connect-timeout 20 --max-time 60 -o "$RUN/info.json" "$SOURCE/latest/download/CrystalOS-Teile.json" || return 1
    IFS=$'\t' read -r VERSION TAG NAME SIZE SUM <<< "$(json "$RUN/info.json" version tag name size sha256)"
    # Everything here ends up in addresses and file names.
    printf '%s\n%s\n%s\n' "$VERSION" "$TAG" "$NAME" | grep -Evq '^[A-Za-z0-9._-]{1,80}$' && return 1
    printf '%s %s\n' "$SIZE" "$SUM" | grep -Eq '^[1-9][0-9]{0,11} [0-9A-Fa-f]{64}$'
}
sha(){ shasum -a 256 "$1" | cut -c1-64 | tr 'a-f' 'A-F'; }
room(){
    local free; free=$(df -k "$WORK" | awk 'NR==2{printf "%.0f",$4*1024}')
    [ "$free" -gt $(($1+500000000)) ] || fail "Auf dem Mac fehlt Platz. Nötig sind $(size_text $(($1+500000000))), frei sind $(size_text "$free")."
}
loaded(){ echo $((BASE+$(length_of "$PART"))); }
# Goes on where it stopped.
fetch(){
    local url="$1" keep="$3" tries=0 code; PART="$2"; [ -n "$keep" ] || rm -f "$PART"
    while :; do
        curl -fsSL -C - -A 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) CrystalOS-USB' --connect-timeout 20 --speed-limit 1000 --speed-time 60 -o "$PART" --url "$url" & JOB=$!
        follow loaded; code=$?; [ $code = 0 ] && [ -s "$PART" ] && return 0
        [ -n "$ERROR" ] && return 1
        case $code in 22|33) [ -n "$keep" ] && [ $tries -lt 3 ] || rm -f "$PART";; esac
        tries=$((tries+1)); [ $tries -lt 7 ] || { fail "${CURRENT:-Crystal OS} ließ sich nicht laden. (curl $code)"; return 1; }
        note "Verbindung unterbrochen, neuer Versuch (curl $code)"; DETAIL='Verbindung unterbrochen, neuer Versuch'; show; sleep $((tries*2))
    done
}
parts(){
    manifest || { fail 'Crystal OS ist auf GitHub gerade nicht erreichbar.'; return 1; }
    note "Crystal OS $VERSION von $SOURCE"; BASE=0; begin 0 "$SIZE" 0
    if [ ! -f "$WORK/Teile.zip" ] || [ "$(sha "$WORK/Teile.zip")" != "$(printf '%s' "$SUM" | tr 'a-f' 'A-F')" ]; then
        fetch "$SOURCE/download/$TAG/$NAME" "$WORK/Teile.zip" || return 1
        [ "$(sha "$WORK/Teile.zip")" = "$(printf '%s' "$SUM" | tr 'a-f' 'A-F')" ] || { rm -f "$WORK/Teile.zip"; fail 'Die geladene Datei ist beschädigt und wurde gelöscht. Bitte noch einmal starten.'; return 1; }
    fi
    DETAIL='Wird entpackt'; show
    unzip -q -o "$WORK/Teile.zip" -d "$WORK/Teile" || { fail 'Die geladene Datei ließ sich nicht entpacken.'; return 1; }
    # Private additions. Nothing but these places is taken from the file.
    if [ -n "$EXTRA" ]; then
        unzip -q -o "$EXTRA" 'sources/$OEM$/$1/CustomSetup/Cursors/*' 'sources/$OEM$/$1/CustomSetup/Schemes.json' 'sources/$OEM$/$1/Drivers/Storage/*' '$WinPEDriver$/*' -d "$WORK/Teile/zusatz" || { fail 'Die Zusatzdatei ließ sich nicht entpacken.'; return 1; }
    fi
}
# The signature of the makers can only be checked by Windows. The names go along, and the setup checks them before it starts a program.
programs(){
    local place="$WORK/Programme" title file url signer size total comma=''
    mkdir -p "$place"; json "$WORK/Teile/apps.json" name file url signer size > "$RUN/apps" && [ -s "$RUN/apps" ] || { fail 'Die Programmliste ist beschädigt.'; return 1; }
    awk -F'\t' '$2!~/^[A-Za-z0-9._-]+$/||$3!~/^https?:\/\/[^ ]+$/||$4~/["\\]/||$4==""||$5!~/^[0-9]+$/{e=1}END{exit e}' "$RUN/apps" || { fail 'Die Programmliste ist beschädigt.'; return 1; }
    total=$(awk -F'\t' '{s+=$5}END{printf "%.0f",s}' "$RUN/apps"); BASE=0; begin 2 "$total" 0; printf '[' > "$WORK/Teile/Installer-Hashes.json"
    while IFS=$'\t' read -r title file url signer size <&3; do
        CURRENT=$title
        if [ -n "$(find "$place/$file" -mtime -7 2>/dev/null)" ]; then note "$title: schon vorhanden"
        else
            fetch "$url" "$place/$file.teil" || return 1
            case "$(head -c 2 "$place/$file.teil" | od -An -tx1 | tr -d ' \n')" in 4d5a|d0cf) ;; *) rm -f "$place/$file.teil"; fail "Der Hersteller von $title hat kein Programm geliefert."; return 1;; esac
            mv "$place/$file.teil" "$place/$file"; touch "$place/$file"; note "$title: vom Hersteller geladen, $(size_text "$(length_of "$place/$file")")"
        fi
        printf '%s{"File":"%s","Hash":"%s","Signer":"%s"}' "$comma" "$file" "$(sha "$place/$file")" "$signer" >> "$WORK/Teile/Installer-Hashes.json"; comma=,
        BASE=$((BASE+size)); DONE=$BASE; show
    done 3< "$RUN/apps"
    printf ']' >> "$WORK/Teile/Installer-Hashes.json"; CURRENT=''
}
percent(){ local p; p=$(tr '\r' '\n' < "$RUN/tool" | sed -n 's/.*(\([0-9][0-9]*\)%).*/\1/p' | tail -n 1); echo $((LOW+(HIGH-LOW)*${p:-0}/100)); }
# wimlib with a place on the bar: from, to, what it does, then its arguments
image_tool(){
    LOW=$1; HIGH=$2; DETAIL=$3; note "$3"; DONE=$LOW; shift 3; : > "$RUN/tool"
    "$WIMLIB" "$@" < "${ORDERS:-/dev/null}" > "$RUN/tool" 2> "$RUN/toolbad" & JOB=$!
    follow percent || { [ -n "$ERROR" ] || fail "Das Windows-Abbild ließ sich nicht verarbeiten. $(tail -n 2 "$RUN/toolbad" | tr '\n' ' ')"; return 1; }
    DONE=$HIGH; show
}
# The official installer of Homebrew. It asks for the password through "sudo -A"; the answer goes straight to sudo and is kept nowhere.
homebrew(){
    [ "$TOOL" != intel ] || { fail "$INTEL"; return 1; }
    id -Gn | grep -qw admin || { fail 'Homebrew fehlt auf diesem Mac, und nur ein Administrator kann es installieren. Bitte mit einem Administrator-Benutzer starten.'; return 1; }
    DETAIL='Homebrew wird installiert, das dauert einige Minuten'; note "$DETAIL"; show
    curl -fsSL --connect-timeout 20 --max-time 120 -o "$RUN/homebrew.sh" "$HOMEBREW" || { fail 'Homebrew ist gerade nicht erreichbar.'; return 1; }
    cat > "$RUN/password" <<'CRYSTAL_ASK'
#!/bin/bash
exec osascript -e 'activate' -e 'text returned of (display dialog "Homebrew wird installiert. Dafür braucht macOS einmal das Passwort, mit dem du dich an diesem Mac anmeldest. Es wird nicht gespeichert." default answer "" with hidden answer with title "Crystal OS" buttons {"Abbrechen","OK"} default button 2 cancel button 1)'
CRYSTAL_ASK
    chmod 700 "$RUN/password"
    NONINTERACTIVE=1 SUDO_ASKPASS="$RUN/password" $NATIVE /bin/bash "$RUN/homebrew.sh" > "$RUN/homebrew.log" 2>&1 & JOB=$!
    follow '' || { [ -n "$ERROR" ] || fail "Homebrew ließ sich nicht installieren. $(tail -n 2 "$RUN/homebrew.log" | tr '\n' ' ')"; return 1; }
    find_tool; [ -n "$BREW" ] || { fail 'Homebrew ließ sich nicht installieren.'; return 1; }
}
INTEL='Homebrew lässt sich auf Macs mit Intel-Chip nicht mehr neu installieren. Bitte den Stick an einem Mac mit Apple-Chip oder an einem Windows-PC erstellen.'
# Homebrew installs the free program wimlib, if it is missing.
tool(){
    find_tool; [ "$TOOL" = ok ] && return 0
    [ "$TOOL" = brew ] || homebrew || return 1
    [ "$TOOL" = ok ] && return 0
    DETAIL='wimlib wird über Homebrew installiert'; note "$DETAIL"; show
    NONINTERACTIVE=1 "$BREW" install wimlib > "$RUN/brew.log" 2>&1 & JOB=$!
    follow '' || { [ -n "$ERROR" ] || fail "Homebrew konnte wimlib nicht installieren. $(tail -n 1 "$RUN/brew.log")"; return 1; }
    find_tool; [ "$TOOL" = ok ] || fail 'Homebrew konnte wimlib nicht installieren.'
}
find_tool(){
    local d; WIMLIB=''; BREW=''; TOOL=intel; NATIVE=''
    [ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = 1 ] && { TOOL=none; NATIVE='arch -arm64'; }
    for d in "$(command -v brew)" /opt/homebrew/bin/brew /usr/local/bin/brew; do [ -x "$d" ] && { BREW=$d; TOOL=brew; break; }; done
    for d in "$(command -v wimlib-imagex)" /opt/homebrew/bin/wimlib-imagex /usr/local/bin/wimlib-imagex; do [ -x "$d" ] && { WIMLIB=$d; TOOL=ok; break; }; done
}
# One edition, packed so that it unpacks fast, in parts below 4 GB. Kept for the next stick.
windows_image(){
    local place="$WORK/Windows"; DONE=40
    if [ "$(cat "$place/Quelle.txt" 2>/dev/null)" != "$KEY" ]; then
        rm -rf "$place"; mkdir -p "$place"; room 16500000000 || return 1
        image_tool 40 720 'Das Windows-Abbild wird umgepackt' export "$IMAGE" "$EDITION" "$place/install.wim" --compress=LZX:20 --check || return 1
        image_tool 720 960 'Das Abbild wird geteilt' split "$place/install.wim" "$place/install.swm" 3800 --check || return 1
        rm -f "$place/install.wim"; printf '%s' "$KEY" > "$place/Quelle.txt"
    else note 'Das Windows-Abbild vom letzten Mal wird verwendet.'; fi
}
# Windows straight from Microsoft: the file its own Media Creation Tool uses. The checksum comes with Crystal OS over a secure connection.
# IMAGE stays empty if everything made from this file is still there.
microsoft(){
    local title url size sum have; IMAGE=''; ESD="$WORK/Windows.esd"
    IFS=$'\t' read -r title url size sum <<< "$(json "$WORK/Teile/windows.json" name url size sha256)"; sum=$(printf '%s' "$sum" | tr 'a-f' 'A-F')
    printf '%s %s %s\n' "$url" "$size" "$sum" | grep -Eq '^https?://[^ "]+ [1-9][0-9]{0,11} [0-9A-F]{64}$' || { fail 'Die Angaben zu Windows sind unvollständig.'; return 1; }
    WINDOWS_SUM=$sum; KEY="$sum|$EDITION"; BASE=0; begin 1 "$size" 0
    if [ "$(cat "$WORK/Microsoft/Quelle.txt" 2>/dev/null)" = "$sum" ] && [ "$(cat "$WORK/Windows/Quelle.txt" 2>/dev/null)" = "$KEY" ]; then note "$title vom letzten Mal wird verwendet."; DONE=$size; show; return 0; fi
    if [ ! -f "$ESD" ]; then
        have=$(length_of "$ESD.teil"); [ "$have" -le "$size" ] || { rm -f "$ESD.teil"; have=0; }
        room $((size-have+17500000000)) || return 1
        note "$title wird bei Microsoft geladen, $(size_text "$size")"; begin 1 "$size" "$have"
        [ "$have" = "$size" ] || { CURRENT='Windows 11'; fetch "$url" "$ESD.teil" keep || { CURRENT=''; return 1; }; CURRENT=''; }
        mv "$ESD.teil" "$ESD"
    fi
    DONE=$size; DETAIL='Wird geprüft'; show; sha "$ESD" > "$RUN/sum" & JOB=$!; follow '' || return 1
    [ "$(cat "$RUN/sum")" = "$sum" ] || { rm -f "$ESD"; fail 'Die Windows-Datei von Microsoft ist beschädigt und wurde gelöscht. Bitte noch einmal starten.'; return 1; }
    note "$title: Prüfsumme von Microsoft stimmt"; IMAGE=$ESD
}
# The file holds the setup medium, the two start systems and the editions. The first three become the usual folders of an ISO.
medium(){
    local place="$WORK/Microsoft" to="$WORK/Microsoft/Medium" f
    [ -d "$place" ] && chmod -R u+w "$place"; rm -rf "$place"; mkdir -p "$to" || return 1
    image_tool 0 20 'Windows wird ausgepackt' apply "$IMAGE" 1 "$to" || return 1
    chmod -R u+w "$to"; rm -f "$to/sources/boot.wim"
    image_tool 20 30 'Das Startsystem wird ausgepackt' export "$IMAGE" 2 "$to/sources/boot.wim" --compress=LZX && image_tool 30 40 'Das Startsystem wird ausgepackt' export "$IMAGE" 3 "$to/sources/boot.wim" --boot || return 1
    for f in sources/boot.wim efi/boot/bootx64.efi; do [ -f "$to/$f" ] || { fail "In der Windows-Datei von Microsoft fehlt $f."; return 1; }; done
    printf '%s' "$WINDOWS_SUM" > "$place/Quelle.txt"
}
boot_image(){
    local own="$WORK/Teile/boot" copy="$WORK/Teile/boot.wim"; cp "$1/sources/boot.wim" "$copy" && chmod u+w "$copy" || { fail 'Das Startprogramm ließ sich nicht kopieren.'; return 1; }
    { printf 'add "%s" /ModernSetup/DarkCrystalSetup.exe\n' "$own/DarkCrystalSetup.exe"; printf 'add "%s" /Windows/System32/winpeshl.ini\n' "$own/winpeshl.ini"
      [ -d "$WORK/Teile/zusatz/\$WinPEDriver\$" ] && printf 'add "%s" /WinPE-Drivers\n' "$WORK/Teile/zusatz/\$WinPEDriver\$"; } > "$RUN/orders"
    ORDERS="$RUN/orders"; image_tool 960 1000 'Das Startprogramm wird eingebaut' update "$copy" 2; local code=$?; ORDERS=''; return $code
}
# Files for the stick: place on the stick, tab, file on this Mac. Later layers win.
layer(){ ( cd "$1" && find . -type f ! -name .DS_Store ) | sed 's#^\./##' | awk -v d="$1" -v p="$2" '{print p $0 "\t" d "/" $0}'; }
WINDOWS_PARTS='^sources/install[0-9]*\.(wim|esd|swm)	'
german(){
    "$WIMLIB" info "$IMAGE" "$EDITION" > "$RUN/about" 2>/dev/null
    grep -Eq 'Architecture: +x86_64' "$RUN/about" && grep -Eq 'Default Language: +de-DE' "$RUN/about" || fail 'Bitte die deutsche ISO von Windows 11 für x64-Geräte nehmen.'
}
assemble(){
    local iso="$1" setup='sources/$OEM$/$1/CustomSetup/'
    tool || return 1
    EDITION='Windows 11 Home'
    if [ -n "$iso" ]; then
        IMAGE="$iso/sources/install.esd"; [ -f "$IMAGE" ] || IMAGE="$iso/sources/install.wim"; [ -f "$IMAGE" ] || { fail 'In dieser ISO-Datei fehlt das Windows-Abbild.'; return 1; }
        KEY="$(length_of "$ISO")|$(ls -ln "$ISO" | awk '{print $6,$7,$8}')|$EDITION"; german && parts || return 1
    else parts && microsoft || return 1; [ -z "$IMAGE" ] || german || return 1; fi
    programs || return 1; begin 3 1000 0
    if [ -z "$iso" ]; then [ -z "$IMAGE" ] || medium || return 1; iso="$WORK/Microsoft/Medium"; fi
    windows_image && boot_image "$iso" || return 1
    [ -n "$ISO" ] || rm -f "$ESD" # everything needed from it is kept unpacked
    { layer "$iso" '' | grep -Eiv "$WINDOWS_PARTS"; layer "$WORK/Teile/media" ''; [ -d "$WORK/Teile/zusatz" ] && layer "$WORK/Teile/zusatz" ''
      cut -f2 "$RUN/apps" | awk -v p="$setup" -v w="$WORK" '{print p "Apps/" $0 "\t" w "/Programme/" $0}'
      printf '%sInstaller-Hashes.json\t%s\n' "$setup" "$WORK/Teile/Installer-Hashes.json"; printf 'sources/boot.wim\t%s\n' "$WORK/Teile/boot.wim"
      layer "$WORK/Windows" 'sources/' | grep '\.swm	'; } > "$RUN/all"
}
finished_iso(){
    local iso="$1"; note 'Die Datei ist bereits ein fertiges Crystal OS.'; begin 3 1000 0; layer "$iso" '' > "$RUN/all"
    [ "$(length_of "$iso/sources/install.wim")" -gt $LIMIT ] || return 0
    tool && rm -rf "$WORK/Geteilt" && mkdir -p "$WORK/Geteilt" && room "$(length_of "$iso/sources/install.wim")" && image_tool 0 1000 'Das Abbild wird geteilt' split "$iso/sources/install.wim" "$WORK/Geteilt/install.swm" 3800 || return 1
    { layer "$iso" '' | grep -Eiv "$WINDOWS_PARTS"; layer "$WORK/Geteilt" 'sources/'; } > "$RUN/all"
}
mounted_at(){ diskutil info -plist "$1" > "$RUN/volume.plist" 2>/dev/null; plist "$RUN/volume.plist" MountPoint; }
written(){ df -k "$USB" 2>/dev/null | awk 'NR==2{printf "%.0f",$3*1024}'; }
compared(){ cat "$RUN/compared" 2>/dev/null; }
put_all(){
    local to from
    while IFS=$'\t' read -r to from <&3; do case "$to" in */*) mkdir -p "$USB/${to%/*}" || return 1;; esac; cp -X "$from" "$USB/$to" || return 1; done 3< "$RUN/plan"
}
compare_all(){
    local to from n=0
    while IFS=$'\t' read -r to from <&3; do cmp -s "$from" "$USB/$to" || { printf '%s' "$to" > "$RUN/bad"; return 1; }; n=$((n+$(length_of "$from"))); echo $n > "$RUN/compared"; done 3< "$RUN/plan"
}
create(){
    local disk="$1" size="$2" chosen="$3" iso="$RUN/iso" f bytes i broken=' Der Stick ist noch nicht fertig und muss neu erstellt werden.'
    ERROR=''; STOPPING=false; CURRENT=''; PAGE=2; mkdir -p "$WORK" || { fail 'Der Ordner für den Download ließ sich nicht anlegen.'; return 1; }
    note '--------------------'; note "Start auf macOS $(sw_vers -productVersion 2>/dev/null)"; note "Stick: $chosen"; note "Windows: ${ISO:-wird bei Microsoft geladen}${EXTRA:+, Zusatzdatei: $EXTRA}"
    begin 0 1 0; rm -rf "$WORK/Teile"
    if [ -z "$ISO" ]; then assemble '' || return 1; else
    DETAIL='Die Windows-Datei wird geöffnet'; show; mkdir -p "$iso"; hdiutil attach -quiet -nobrowse -readonly -mountpoint "$iso" "$ISO" || { fail 'macOS konnte die ISO-Datei nicht öffnen.'; return 1; }
    MOUNTED="$iso"
    for f in sources/boot.wim efi/boot/bootx64.efi; do [ -f "$iso/$f" ] || { fail "In dieser ISO-Datei fehlt $f. Sie ist keine Windows-Installation."; return 1; }; done
    if [ -f "$iso/ModernSetup/media.tag" ]; then finished_iso "$iso" || return 1; else assemble "$iso" || return 1; fi; fi
    awk -F'\t' '{k=tolower($1);if(!(k in s))o[++n]=k;s[k]=$0}END{for(i=1;i<=n;i++)print s[o[i]]}' "$RUN/all" > "$RUN/plan"
    cut -f2 "$RUN/plan" | tr '\n' '\0' | xargs -0 ls -lnd > "$RUN/sizes" || { fail 'Nicht alle Dateien sind vorhanden.'; return 1; }
    [ "$(awk '{if($5>m)m=$5}END{printf "%.0f",m}' "$RUN/sizes")" -le $LIMIT ] || { fail 'Eine Datei ist zu groß für den Stick.'; return 1; }
    bytes=$(awk '{s+=$5}END{printf "%.0f",s}' "$RUN/sizes"); note "$(wc -l < "$RUN/plan" | tr -d ' ') Dateien, zusammen $(size_text "$bytes")"
    [ $((bytes+300000000)) -lt "$size" ] || { fail "Der Stick ist zu klein. Nötig sind $(size_text $((bytes+300000000)))."; return 1; }
    begin 4 1 0 'Dauert nur einen Moment'
    # The number of a disk can change when something is plugged in. The stick must still be exactly the chosen one.
    find_sticks > "$RUN/again"; [ "$(grep "^$disk|" "$RUN/again" | cut -d'|' -f1-3)" = "$chosen" ] || { fail 'Der gewählte Stick wurde gewechselt. Es wurde nichts gelöscht.'; return 1; }
    note 'Stick löschen'; diskutil eraseDisk FAT32 CRYSTALOS MBRFormat "/dev/$disk" > "$RUN/erase" 2>&1 || { fail "Der Stick ließ sich nicht löschen. $(tail -n 1 "$RUN/erase")"; return 1; }
    USB=$(mounted_at "${disk}s1"); [ -n "$USB" ] && [ -d "$USB" ] || { fail 'Der gelöschte Stick wurde nicht geöffnet.'; return 1; }
    note 'Dateien schreiben'; begin 5 "$bytes" 0
    put_all 2> "$RUN/copy" & JOB=$!
    follow written "$broken" || { [ -n "$ERROR" ] || fail "Das Schreiben ist fehlgeschlagen. $(tail -n 1 "$RUN/copy") Falls macOS nach Zugriff auf Wechselmedien fragt, bitte erlauben."; return 1; }
    sync
    # Opened again, so that the files come from the stick and not from the memory of the Mac.
    diskutil unmountDisk "/dev/$disk" > /dev/null 2>&1 || diskutil unmountDisk force "/dev/$disk" > /dev/null 2>&1; diskutil mountDisk "/dev/$disk" > /dev/null 2>&1
    USB=$(mounted_at "${disk}s1"); [ -n "$USB" ] && [ -d "$USB" ] || { fail 'Der Stick ließ sich zum Prüfen nicht öffnen.'; return 1; }
    note 'Stick prüfen'; begin 6 "$bytes" 0; echo 0 > "$RUN/compared"
    compare_all & JOB=$!
    follow compared "$broken" || { [ -n "$ERROR" ] || fail "Der Stick hat Daten falsch gespeichert ($(cat "$RUN/bad" 2>/dev/null)). Er ist wahrscheinlich defekt."; return 1; }
    for i in 1 2 3 4 5; do diskutil eject "/dev/$disk" > /dev/null 2>&1 && break; sleep 2; done
    note 'Fertig. Alle Dateien wurden zurückgelesen und stimmen.'
}
# The private additions are found by themselves, in the downloads or next to a Windows file of one's own.
find_files(){
    local d
    EXTRA=''; for d in "${ISO%/*}" "$HOME/Downloads"; do [ -n "$d" ] && [ -f "$d/CrystalOS-Zusatz.zip" ] && { EXTRA="$d/CrystalOS-Zusatz.zip"; break; }; done
}
choose_iso(){ local f; f=$(ask 'return POSIX path of (choose file with prompt "Windows-11-ISO wählen" of type {"iso","public.iso-image"})'); [ -n "$f" ] && ISO=$f; }
detach(){ [ -n "$MOUNTED" ] && { hdiutil detach -quiet "$MOUNTED" 2>/dev/null || hdiutil detach -quiet -force "$MOUNTED" 2>/dev/null; MOUNTED=''; }; }
tidy(){
    end_job; detach; [ -d "$WORK" ] && rm -rf "$WORK/Teile" "$WORK/Geteilt"
    [ -n "$UI" ] && { printf '{"quit":true}' > "$RUN/state"; sleep .5; kill "$UI" 2>/dev/null; }
    [ -n "$AWAKE" ] && kill "$AWAKE" 2>/dev/null
    [ -n "$RUN" ] && [ -d "$RUN" ] && rmdir "$RUN/iso" 2>/dev/null; [ -n "$RUN" ] && [ -z "$MOUNTED" ] && rm -f "$RUN"/* && rmdir "$RUN" 2>/dev/null
}
work(){
    local line; line=$(grep "^$1|$2|" "$RUN/sticks" | cut -d'|' -f1-3 | head -n 1); [ -n "$line" ] || return 0
    if create "$1" "$2" "$line"; then PAGE=3; else PAGE=4; fi
    detach; rm -rf "$WORK/Teile" "$WORK/Geteilt"; show
}

# Plain dialogs of macOS, if the own window does not open.
ask(){ osascript -e 'on run a' -e 'activate' -e "$1" -e 'end run' "${@:2}" 2>/dev/null; }
with_dialogs(){
    local list choice line
    find_tool; [ "$TOOL" != intel ] || { ask 'display dialog (item 1 of a) with title "Crystal OS" buttons {"OK"} default button 1' "$INTEL"; return 1; }
    find_files
    manifest || { ask 'display dialog "Die neueste Version ist gerade nicht erreichbar." with title "Crystal OS" buttons {"OK"} default button 1'; return 1; }
    while :; do
        find_sticks > "$RUN/sticks"
        [ -s "$RUN/sticks" ] && break
        ask 'display dialog "Bitte einen USB-Stick mit mindestens 16 GB einstecken." with title "Crystal OS" buttons {"Beenden","Weiter"} default button 2 cancel button 1' > /dev/null || return 1
    done
    list=(); while IFS='|' read -r a b c d; do list+=("$a  -  $c, $(size_text "$b"), $d"); done < "$RUN/sticks"
    choice=$(ask 'return choose from list a with title "Crystal OS" with prompt "Welcher USB-Stick?"' "${list[@]}"); [ -n "$choice" ] && [ "$choice" != false ] || return 1
    ask 'display dialog "ALLES auf diesem Stick wird gelöscht:" & return & item 1 of a with title "Crystal OS" with icon caution buttons {"Abbrechen","Löschen und erstellen"} default button 1 cancel button 1' "$choice" > /dev/null || return 1
    line=$(grep "^${choice%% *}|" "$RUN/sticks"); work "${choice%% *}" "$(printf '%s' "$line" | cut -d'|' -f2)"; say ''
    if [ "$PAGE" = 3 ]; then say 'Fertig. Der USB-Stick ist bereit.'; ask 'display dialog "Der USB-Stick ist bereit." with title "Crystal OS" buttons {"OK"} default button 1' > /dev/null
    else say "$ERROR"; ask 'display dialog (item 1 of a) with title "Crystal OS" with icon stop buttons {"OK"} default button 1' "$ERROR" > /dev/null; return 1; fi
}
mac(){
    WORK="$HOME/Library/Caches/CrystalOS-USB"; AWAKE=''
    RUN=$(mktemp -d "${TMPDIR:-/tmp}/crystalos.XXXXXX") || exit 1
    trap tidy EXIT; trap 'exit 130' INT TERM HUP
    write_window
    caffeinate -i -w $$ > /dev/null 2>&1 & AWAKE=$!
    say 'Crystal OS wird geöffnet. Dieses Terminal bitte offen lassen.'
    osascript -l JavaScript "$RUN/ui.js" "$RUN" > "$RUN/ui.log" 2>&1 & UI=$!
    local i; for i in $(seq 1 40); do [ -f "$RUN/answer" ] && { WINDOW=1; break; }; kill -0 "$UI" 2>/dev/null || break; sleep .5; done
    if [ "$WINDOW" = 0 ]; then kill "$UI" 2>/dev/null; UI=''; with_dialogs; return; fi
    listen; find_tool; show
    manifest && { LATEST="Version $VERSION  ·  $(size_text "$SIZE")"; READY=true; } || LATEST='GitHub ist gerade nicht erreichbar'
    local old='-' tick=0
    while kill -0 "$UI" 2>/dev/null; do
        if [ "$PAGE" = 0 ] && [ $((tick%6)) = 0 ]; then
            find_sticks > "$RUN/sticks"; STICKS=$(sticks_json); find_files; find_tool
            [ $READY = false ] && [ $((tick%60)) = 30 ] && manifest && { LATEST="Version $VERSION  ·  $(size_text "$SIZE")"; READY=true; }
            [ "$STICKS$LATEST$ISO$EXTRA$TOOL" = "$old" ] || { old="$STICKS$LATEST$ISO$EXTRA$TOOL"; show; }
        fi
        tick=$((tick+1)); listen
        case "$ANSWER" in
            'start '*) if [ $READY = true ]; then set -- $ANSWER; work "$2" "$3"; fi;;
            remove) chmod -R u+w "$WORK/Microsoft" 2>/dev/null; rm -rf "$WORK/Programme" "$WORK/Windows" "$WORK/Microsoft" "$WORK/Windows.esd" "$WORK/Windows.esd.teil" "$WORK/Teile.zip"; REMOVED=true; show;;
            pick) choose_iso; tick=0; continue;;
            auto) ISO=''; tick=0; continue;;
            log) open_log;;
            again) PAGE=0; STICKS=null; old='-'; tick=0; show;;
            close) break;;
        esac
        sleep .4
    done
}
windows(){ say 'Windows erkannt. Crystal OS wird in PowerShell geöffnet.'; powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "irm '$POWERSHELL' | iex"; }
main(){
    case "$(uname -s)" in
        Darwin) mac;;
        MINGW*|MSYS*|CYGWIN*) windows;;
        Linux) if grep -qi microsoft /proc/version 2>/dev/null; then windows; else say 'Dieser Installer läuft auf Windows und auf dem Mac.'; return 1; fi;;
        *) say 'Dieser Installer läuft auf Windows und auf dem Mac.'; return 1;;
    esac
}
write_window(){
cat > "$RUN/ui.html" <<'CRYSTAL_HTML'
<!doctype html><html lang="de"><head><meta charset="utf-8"><title>#0 start</title><style>
*{box-sizing:border-box;margin:0;user-select:none;-webkit-user-select:none}
body{width:960px;height:560px;overflow:hidden;background:#0c0c0e;color:#f1eee6;font:15px "Segoe UI",-apple-system,"Helvetica Neue",sans-serif;cursor:default}
canvas{position:absolute;left:0;top:0;width:500px;height:560px}
.mid{position:absolute;text-align:center}.word{left:116px;top:80px;width:264px;height:264px;line-height:256px;font-size:46px;font-weight:200}.word.long{font-size:34px}
.head{left:28px;top:406px;width:440px;font-size:20px;font-weight:600}.sub{left:48px;top:440px;width:400px;color:#96969c;line-height:1.35;white-space:pre-line}
.bad .head{color:#ff8a70}
#right{position:absolute;left:520px;top:0;width:392px;height:560px}
h2{position:absolute;font-size:20px;font-weight:600}.quiet{color:#96969c}.soft{color:#c4c3c0}
.stick{position:absolute;left:0;width:392px;height:58px;padding:8px 8px 0 48px;cursor:pointer;background:none;border:0;color:#c4c3c0;font:inherit;text-align:left}
.stick:hover,.stick:focus-visible{background:#141417;outline:0}.stick.on{background:#1e1c1a;color:#f1eee6;font-weight:600}
.stick:before{content:"";position:absolute;left:18px;top:25px;width:8px;height:8px;border-radius:50%;background:#5c5c62}.stick.on:before{background:#fffaf0;left:16px;top:23px;width:12px;height:12px;box-shadow:0 0 18px 5px rgba(255,227,184,.35)}
.stick b{display:block;font-size:16px;font-weight:inherit;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.stick small{font-size:13px;font-weight:400;color:#96969c}
.go{position:absolute;left:172px;top:484px;width:220px;height:44px;border:0;border-radius:22px;background:#ffe3b8;color:#0c0c0e;font:600 15px "Segoe UI",-apple-system,sans-serif;cursor:pointer}
.go:hover{background:#fffaf0}.go:disabled{background:#2b2b30;color:#96969c;cursor:default}
.word2{position:absolute;left:0;top:484px;height:44px;border:0;padding:0;background:none;color:#c4c3c0;font:inherit;cursor:pointer}.word2:hover{color:#ffe3b8}
.go:focus-visible,.word2:focus-visible{outline:2px solid #fffaf0;outline-offset:2px}
.step{position:absolute;left:40px;width:352px;display:flex;justify-content:space-between;color:#96969c;font-size:16px}.step:before{content:"";position:absolute;left:-31px;top:8px;width:6px;height:6px;border-radius:50%;background:#4a4a51}
.step.past{color:#c4c3c0}.step.past:before{background:#ffe3b8}.step.now{color:#f1eee6;font-weight:600;font-size:18px}.step.now:before{background:#fffaf0;left:-33px;top:7px;width:10px;height:10px;box-shadow:0 0 18px 6px rgba(255,227,184,.35)}
.step span:last-child{font-size:14px;font-weight:400}.step.now span:last-child{color:#ffe3b8}
.row{position:absolute;left:0;display:flex;gap:20px;color:#c4c3c0;align-items:center}.row i{font:200 24px "Segoe UI",-apple-system,sans-serif;color:#ffe3b8;width:16px}
</style></head><body><canvas id="c" width="1000" height="1120"></canvas><div class="mid word" id="word"></div><div class="mid head" id="head"></div><div class="mid sub" id="sub"></div><div id="right"></div>
<script>
var S={page:0,sticks:null,latest:'Neueste Version wird gesucht …',ready:false},chosen='',sure=0,shown=0,count=0,view=-1,last='';
var steps=['Crystal OS laden','Windows laden','Programme laden','Windows vorbereiten','Stick löschen','Dateien schreiben','Stick prüfen'];
// The page answers through its title; the program around it reads that.
function tell(t){document.title='#'+(++count)+' '+t}
function el(tag,cls,text,style){var e=document.createElement(tag);if(cls)e.className=cls;if(text!=null)e.textContent=text;if(style)e.style.cssText=style;return e}
function find(){return (S.sticks||[]).filter(function(s){return s.id+'|'+s.size+'|'+s.name===chosen})[0]}
function key(s){return s.id+'|'+s.size+'|'+s.name}
function update(s){S=s;if(!find()&&view===1)view=0;if(s.page===2&&view<2)view=2;if(s.page>2)view=s.page;if(s.page===0&&(view<0||view>2))view=0;draw()}
function texts(w,h,s,bad){word.textContent=w;word.className='mid word'+(w.length>8?' long':'');head.textContent=h;sub.textContent=s;document.body.className=bad?'bad':''}
function button(cls,text,fn,off){var b=el('button',cls,text);b.disabled=!!off;b.onclick=fn;return b}
function draw(){
  var now=Date.now(),asked=now-sure<5000,sign=JSON.stringify([S,chosen,view,asked]);if(sign===last)return;last=sign;
  var r=document.getElementById('right');r.textContent='';var pick=find();
  if(view===0){
    texts('USB','Crystal OS auf einen USB-Stick',S.latest+'\n'+(S.iso||'Windows 11 kommt direkt von Microsoft')+(S.extra?'\nmit deiner Zusatzdatei':''));r.append(el('h2','','Welcher Stick?','top:50px'),el('div','quiet','Mindestens 16 GB','position:absolute;top:80px;font-size:14px'));
    var l=S.sticks;if(!l||!l.length)r.append(el('div','soft',l?'Kein passender USB-Stick gefunden. Steck einen ein, er erscheint hier von selbst.':'Sticks werden gesucht …','position:absolute;top:124px;width:380px;line-height:1.35'));
    else l.slice(0,4).forEach(function(s,i){var b=el('button','stick'+(key(s)===chosen?' on':''),null,'top:'+(112+i*66)+'px');b.append(el('b','',s.name+'  ·  '+s.text),el('small','',s.note));b.onclick=function(){chosen=key(s);draw()};r.append(b)});
    if(S.tool==='intel')r.append(el('div','soft','Homebrew lässt sich auf Macs mit Intel-Chip nicht mehr neu installieren. Bitte einen Mac mit Apple-Chip oder einen Windows-PC nehmen.','position:absolute;top:384px;width:380px;line-height:1.35'));
    else{var p=button('word2',S.iso?'Andere ISO-Datei wählen':'Eigene Windows-ISO verwenden',function(){tell('pick')});p.style.top='418px';r.append(p);if(S.iso)r.append(button('word2','Doch automatisch',function(){tell('auto')}))}
    r.append(button('go','Weiter',function(){view=1;draw()},!pick||!S.ready||S.tool==='intel'));
  }else if(view===1){
    texts('Achtung','Alles auf dem Stick wird gelöscht','Das lässt sich nicht rückgängig machen.',true);
    r.append(el('h2','','Dieser Stick wird gelöscht','top:98px'),el('div','',pick.name+'  ·  '+pick.text,'position:absolute;top:144px;font-size:26px;font-weight:200;white-space:nowrap'),el('div','soft',pick.note,'position:absolute;top:188px'),
      el('div','quiet','Danach startet jeder PC mit UEFI davon und richtet Crystal OS ein.'+(S.tool==='brew'?' Vorher installiert Homebrew das freie Programm wimlib auf diesem Mac.':S.tool==='none'?' Vorher werden Homebrew und das freie Programm wimlib auf diesem Mac installiert. Dafür wirst du nach deinem Mac-Passwort gefragt.':''),'position:absolute;top:236px;width:380px;line-height:1.35'),
      button('word2','Zurück',function(){view=0;draw()}),button('go','Löschen und erstellen',function(){tell('start '+pick.id+' '+pick.size)}));
  }else if(view===2){
    texts(Math.floor((S.whole||0)*100)+' %',steps[S.step||0],S.detail||'');
    var y=0;steps.forEach(function(t,i){if(i===1&&S.iso)return;var e=el('div','step'+(i===S.step?' now':i<S.step?' past':''),null,'top:'+(100+46*y++)+'px');e.append(el('span','',t),el('span','',i<S.step?'fertig':i===S.step?Math.floor((S.part||0)*100)+' %':''));r.append(e)});
    r.append(button('word2',S.stopping?'Wird abgebrochen …':asked?'Wirklich abbrechen?':'Abbrechen',function(){if(Date.now()-sure<5000)tell('stop');else{sure=Date.now();draw();setTimeout(draw,5100)}}));
  }else if(view===3){
    texts('Fertig','Der USB-Stick ist bereit','Alle Dateien wurden zurückgelesen und stimmen.');r.append(el('h2','','So geht es weiter','top:98px'));
    ['Stick abziehen und in den Windows-PC stecken','Beim Einschalten F12, F11, F8 oder Esc drücken','Den USB-Stick auswählen','Crystal OS führt durch den Rest'].forEach(function(t,i){var e=el('div','row',null,'top:'+(142+i*52)+'px');e.append(el('i','',i+1),el('span','',t));r.append(e)});
    r.append(button('word2',S.removed?'Gelöscht':'Geladenes löschen',function(){tell('remove')},S.removed),button('go','Schließen',function(){tell('close')}));
  }else{
    texts('Stopp','Es hat nicht geklappt','',true);r.append(el('h2','','Was passiert ist','top:98px'),el('div','soft',S.error||'','position:absolute;top:140px;width:390px;line-height:1.4'),button('go','Noch einmal',function(){chosen='';tell('again')}));
  }
  if(view>1){var o=button('word2','Protokoll öffnen',function(){tell('log')});o.style.top='418px';r.append(o)}
}
var word=document.getElementById('word'),head=document.getElementById('head'),sub=document.getElementById('sub'),g=document.getElementById('c').getContext('2d');
function ring(ms){
  var bad=view===1||view===4,rgb=bad?[255,138,112]:[255,227,184],rest=[43,43,48],cx=248,cy=212,r=132,turn=ms%4200/4200,tail=.34;
  if(view===2){shown+=((S.whole||0)-shown)*.12;turn=shown;tail=Math.max(.002,shown)}else if(view===3)turn=tail=.999;else if(bad)turn=.62;
  var pulse=.5+.5*Math.sin(ms/3600*2*Math.PI),a=turn*2*Math.PI,x=cx+r*Math.sin(a),y=cy-r*Math.cos(a),i;
  g.setTransform(2,0,0,2,0,0);g.clearRect(0,0,500,560);
  var glow=g.createRadialGradient(x,y,0,x,y,r*1.42);for(i=0;i<=16;i++)glow.addColorStop(i/16,'rgba('+rgb+','+(.5+.1*pulse)*(Math.exp(-4.4*i/16)-Math.exp(-4.4))/(1-Math.exp(-4.4))+')');
  g.fillStyle=glow;g.fillRect(0,0,500,560);g.fillStyle='#0c0c0e';g.beginPath();g.arc(cx,cy,r,0,7);g.fill();g.strokeStyle='rgb('+rest+')';g.lineWidth=1.5;g.stroke();
  for(i=0;i<60;i++){var p=Math.pow((i+1)/60,2.2),k=.16+.84*p,from=(turn-tail+tail*i/60)*2*Math.PI-Math.PI/2;g.strokeStyle='rgb('+rest.map(function(c,n){return Math.round(c+(rgb[n]-c)*k)})+')';g.lineWidth=1.5+3*p;g.beginPath();g.arc(cx,cy,r,from,from+tail/60*2*Math.PI+.007);g.stroke()}
  g.fillStyle='#fffaf0';g.beginPath();g.arc(x,y,8+pulse,0,7);g.fill();requestAnimationFrame(ring);
}
view=0;draw();requestAnimationFrame(ring);tell('ready');
</script></body></html>
CRYSTAL_HTML
cat > "$RUN/ui.js" <<'CRYSTAL_JS'
// The window on a Mac: osascript -l JavaScript ui.js <folder>
// Shows ui.html, passes the file "state" to it and writes its answers to the file "answer".
ObjC.import('Cocoa');ObjC.import('WebKit');
function read(path){const s=$.NSString.stringWithContentsOfFileEncodingError(path,$.NSUTF8StringEncoding,null);return s.isNil()?'':ObjC.unwrap(s)}
function write(path,text){$(text).writeToFileAtomicallyEncodingError(path,true,$.NSUTF8StringEncoding,null)}
function run(argv){
  const dir=argv[0],app=$.NSApplication.sharedApplication,area=$.NSMakeRect(0,0,960,560);
  app.setActivationPolicy(0);
  const win=$.NSWindow.alloc.initWithContentRectStyleMaskBackingDefer(area,1|2|4,2,false);
  win.releasedWhenClosed=false;win.title='Crystal OS · USB-Stick erstellen';win.titlebarAppearsTransparent=true;
  win.appearance=$.NSAppearance.appearanceNamed('NSAppearanceNameDarkAqua');win.backgroundColor=$.NSColor.colorWithSRGBRedGreenBlueAlpha(12/255,12/255,14/255,1);
  const web=$.WKWebView.alloc.initWithFrameConfiguration(area,$.WKWebViewConfiguration.alloc.init);
  web.loadHTMLStringBaseURL($(read(dir+'/ui.html')),$());win.contentView=web;win.center;
  app.finishLaunching;win.makeKeyAndOrderFront($());app.activateIgnoringOtherApps(true);
  let last='',title='',closable=true;
  while(true){
    const e=app.nextEventMatchingMaskUntilDateInModeDequeue(4294967295,$.NSDate.dateWithTimeIntervalSinceNow(.1),'kCFRunLoopDefaultMode',true);
    if(!e.isNil())app.sendEvent(e);
    const t=ObjC.unwrap(web.title)||'';
    if(t!==title&&/^#[1-9]/.test(t)){title=t;write(dir+'/answer',t.slice(1)+'\n')}
    if(!title)continue; // the page is not there yet
    const s=read(dir+'/state');
    if(s&&s!==last){
      let state;try{state=JSON.parse(s)}catch(x){continue}
      last=s;if(state.quit)return;
      web.evaluateJavaScriptCompletionHandler($('update('+JSON.stringify(state)+')'),$());
      // While the stick is being written, only the button in the window stops the work.
      if((state.page!==2)!==closable){closable=state.page!==2;win.styleMask=closable?1|2|4:1|4}
    }
    if(!win.isVisible&&!win.isMiniaturized&&!app.isHidden){write(dir+'/answer','999999 close\n');return}
  }
}
CRYSTAL_JS
}
# Read completely before anything runs: a broken download starts nothing.
main "$@" < /dev/null; exit $?
