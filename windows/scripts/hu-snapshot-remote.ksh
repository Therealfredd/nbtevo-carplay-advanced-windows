# Read-only snapshot of the NBT Evo head unit (hu-omap) for the Windows CarPlay Advanced tools.
# Run on hu-omap with /bin/ksh. It only reads: every file below is streamed to stdout as
#   @@F <size> <path>  <raw bytes>  @@E <size read again afterwards>
# links as "@@L <path>" + "ls -ld" + "@@LEND", text blocks as "@@T <name>" ... "@@TEND", and the stream ends with "@@END".
# Uses only tools every image has (no printf, awk, head): echo, cat, wc, ls, df, uname.
# CPA_ROOT (tests only) prefixes every path; empty on the car.
R=${CPA_ROOT:-}

# Single files the installer and the plugin may replace, link over or read for its checks.
FILES='/bin/start_screen.sh
/opt/conn/bin/carplay/mm-ipod
/opt/conn/bin/Connectivity
/opt/conn/data/carplay/carplay.ini
/opt/conn/lib/carplay/devctrl/libconn_carplay.so
/opt/hmi/ID5/data/ro/version.txt
/opt/hmi/data/ro/mini/id5/widget/generated/Spec_State_Merged.pbw
/opt/hmi/ID5/data/ro/mini/id5/widget/generated/Spec_State_Merged.pbw
/opt/hmi/data/ro/common/widget/generated/Spec_State_Merged.pbw
/opt/hmi/ID5/data/ro/common/widget/generated/Spec_State_Merged.pbw'

# Folders copied whole: the head unit's writable HMI data (settings, app plugins, the plugin's switches), Connectivity's working
# CarPlay files, the CarPlay template folder, and any earlier installer backups.
DIRS='/var/opt/hmi/data/rw
/var/opt/conn
/opt/conn/data/carplay
/var/opt/carplay-advanced-backups'

# Folders listed only (names, sizes, dates, links), to see later what changed.
LISTS='/bin
/opt/conn/bin
/opt/conn/bin/carplay
/opt/conn/lib/carplay/devctrl
/var/opt
/var/opt/hmi/data/rw/Plugins
/opt/hmi/ID5/data/ro/Plugins'

emit_file() {
    ef=$1
    if [ -L "$R$ef" ]; then
        echo "@@L $ef"; ls -ld "$R$ef" 2>&1; echo '@@LEND'; return 0
    fi
    if [ ! -f "$R$ef" ]; then
        if [ -e "$R$ef" ]; then echo "@@O $ef"; else echo "@@X $ef"; fi
        return 0
    fi
    if [ ! -r "$R$ef" ]; then echo "@@U $ef"; return 0; fi
    es=$(wc -c < "$R$ef") || { echo "@@U $ef"; return 0; }
    es=$(echo $es)
    echo "@@F $es $ef"
    cat "$R$ef"
    es2=$(wc -c < "$R$ef")
    es2=$(echo $es2)
    echo "@@E $es2"
}

walk() {
    echo "@@D $1"
    for wf in "$R$1"/* "$R$1"/.[!.]*; do
        if [ ! -e "$wf" ] && [ ! -L "$wf" ]; then continue; fi
        wp=${wf#"$R"}
        if [ -d "$wf" ] && [ ! -L "$wf" ]; then walk "$wp"; else emit_file "$wp"; fi
    done
}

echo "@@BEGIN 1 $(uname -n)"
echo '@@T uname'; uname -a 2>&1; echo '@@TEND'
echo '@@T df'; df -k -P "$R/bin/" "$R/opt/" "$R/var/" 2>&1; echo '@@TEND'
for l in $LISTS; do
    echo "@@T ls $l"; ls -la "$R$l" 2>&1; echo '@@TEND'
done
for f in $FILES; do emit_file "$f"; done
for d in $DIRS; do
    if [ -d "$R$d" ]; then walk "$d"; elif [ -L "$R$d" ]; then emit_file "$d"; else echo "@@X $d"; fi
done
echo '@@END'
