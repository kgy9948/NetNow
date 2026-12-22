// NetNow 부팅 애니메이션 장면 (NowKit/Boot/gen_boot.py 가 만든 파일. 고치려면 거기서)
internal static class BootScene
{
    public static readonly int Light = 0x9AD23A, Dark = 0x4E8A12, Ms = 980;
    public static readonly string[] Parts =
    {
        "S|M54,31l18,7v13c0,12 -8,21 -18,25c-10,-4 -18,-13 -18,-25v-13z|tr 80 520 0 1 io",
        "S|M54,54l10,10M54,54l-10,10|tr 500 720 0 1;a 480 520 0 1",
        "F|M49.4,51a4.6,4.6 0 1,0 9.2,0a4.6,4.6 0 1,0 -9.2,0z|p 54 51;s 460 640 0 1 b;s 700 780 1 1.25;s 780 900 1 0.8",
        "W|700",
    };
}
