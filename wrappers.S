.intel_syntax noprefix
.section .text
.global menu_entry,tick_entry,original_misc,_original_misc
.extern _find_menu,_find_tick
.set CODE,0x1ed000
.macro base
 call 991f
991: pop ebx
 .set delta\@,CODE+991b-menu_entry
 sub ebx,offset delta\@
.endm
menu_entry:
 push ebp
 mov ebp,esp
 push ebx
 sub esp,4
 base
 push dword ptr [ebp+8]
 push ebx
 call _find_menu
 add esp,8
 lea esp,[ebp-4]
 pop ebx
 pop ebp
 ret

tick_entry:
 pushfd
 pushad
 mov ebp,esp
 sub esp,528
 and esp,-16
 fxsave [esp]
 base
 sub esp,12
 push ebx
 call _find_tick
 add esp,16
 fxrstor [esp]
 mov esp,ebp
 popad
 popfd
 .byte 0xe9
 .long 0x1ea000-(CODE+.-menu_entry+4)

# cdecl(float), displaced native MISC prologue.
original_misc:
_original_misc:
 push ebp
 mov ebp,esp
 push ebx
 sub esp,0x154
 .byte 0xe9
 .long 0x6c050-(CODE+.-menu_entry+4)
