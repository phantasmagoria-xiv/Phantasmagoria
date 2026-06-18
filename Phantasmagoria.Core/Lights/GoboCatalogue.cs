namespace Phantasmagoria.Core.Lights;

public sealed record Gobo(int Id, string Name, string TexturePath);

// Masks the game's own level lights project, found in its zone files. Ids travel in scenes, so an entry keeps its id for good.
public static class GoboCatalogue
{
    public static readonly IReadOnlyList<Gobo> All =
    [
        new(1, "Arched lattice window", "bg/ffxiv/fst_f1/twn/common/texture/_f1t0_ia1_win4_i.tex"),
        new(2, "Tall leaded window", "bg/ex1/02_dra_d2/dun/d2d3/texture/d2d3_a0_stc03_i.tex"),
        new(3, "Ornate grille", "bg/ex1/02_dra_d2/dun/d2d5/texture/d2d5_a0_msk01_i.tex"),
        new(4, "Diamond panes", "bg/ex2/02_est_e3/evt/e3e1/texture/e3e1_a1_mado1_i.tex"),
        new(5, "Gridded arch", "bg/ex2/02_est_e3/evt/e3e7/texture/e3e7_a0_win01_i.tex"),
        new(6, "Gothic gallery", "bg/ex2/02_est_e3/evt/e3e7/texture/e3e7_a0_win02_i.tex"),
        new(7, "Wide gridded windows", "bg/ex2/02_est_e3/evt/e3e7/texture/e3e7_a0_win03_i.tex"),
        new(8, "High grid window", "bg/ex2/02_est_e3/fld/e3f3/texture/e3f3_f1_win01_i.tex"),
        new(9, "Stained glass, blue", "bg/ffxiv/fst_f1/dun/f1d2/texture/f1d2_a3_stgr1_i.tex"),
        new(10, "Fan-topped window", "bg/ffxiv/fst_f1/evt/f1e4/texture/f1e4_00_wind1_i.tex"),
        new(11, "Fan cut-out", "bg/ffxiv/fst_f1/evt/f1e4/texture/f1e4_00_wind2_i.tex"),
        new(12, "Twin blue arches", "bg/ffxiv/fst_f1/evt/f1e6/texture/f1e6_a0_wall1_i.tex"),
        new(13, "Cathedral window", "bg/ffxiv/fst_f1/evt/f1e6/texture/f1e6_a1_win01_i.tex"),
        new(14, "Cathedral window, blue", "bg/ffxiv/fst_f1/evt/f1e6/texture/f1e6_a1_win02_i.tex"),
        new(15, "Row of saints", "bg/ffxiv/fst_f1/evt/f1e6/texture/f1e6_a3_wall3_i.tex"),
        new(16, "Tall arch", "bg/ffxiv/fst_f1/twn/f1tg/texture/f1tg_a1_lmask1_i.tex"),
        new(17, "Shell windows", "bg/ffxiv/fst_f1/twn/f1ti/texture/f1ti_00_wdmt2_i.tex"),
        new(18, "Star lattice", "bg/ex2/01_gyr_g3/dun/g3d1/texture/g3d1_a1_stc01_i.tex"),
        new(19, "Arched lattice", "bg/ffxiv/lak_l1/evt/l1e1/texture/l1e1_a1_wind1_i.tex"),
        new(20, "Blue flame", "bg/ffxiv/lak_l1/rad/l1r1/texture/l1r1_a1_ent3_i.tex"),
        new(21, "Crystal shard", "bg/ffxiv/lak_l1/rad/l1r1/texture/l1r1_a1_wind1_i.tex"),
        new(22, "Rippling water", "bg/ex4/02_mid_m5/dun/m5d4/texture/m5d4_a3_wat01_i.tex"),
        new(23, "Soft pool", "bg/ex3/01_nvt_n4/dun/n4d3/texture/n4d3_a0_lsf01_i.tex"),
        new(24, "Shaft of light", "bg/ex3/01_nvt_n4/dun/n4d4/texture/n4d4_a2_lsf01_i.tex"),
        new(25, "Shrine glass", "bg/ex3/01_nvt_n4/dun/n4d8/texture/n4d8_a3_gla01_i.tex"),
        new(26, "Rose fan", "bg/ex3/01_nvt_n4/dun/n4d9/texture/n4d9_a1_lmk01_i.tex"),
        new(27, "Three arches", "bg/ex3/01_nvt_n4/dun/n4d9/texture/n4d9_a1_lmk02_i.tex"),
        new(28, "Tracery window", "bg/ex3/01_nvt_n4/dun/n4d9/texture/n4d9_a1_lmk03_i.tex"),
        new(29, "Twin lancets", "bg/ex3/01_nvt_n4/dun/n4d9/texture/n4d9_a1_lmk04_i.tex"),
        new(30, "Paper screen", "bg/ex3/01_nvt_n4/fld/n4f1/texture/n4f1_a2_win01_i.tex"),
        new(31, "Lantern window", "bg/ex3/01_nvt_n4/fld/n4f4/texture/n4f4_x1_win01_i.tex"),
        new(32, "Dappled leaves", "bg/ex3/01_nvt_n4/fld/n4f5/texture/n4f5_v1_xxx00_i.tex"),
        new(33, "Stained glass gallery", "bg/ex3/01_nvt_n4/fld/n4fa/texture/n4fa_b1_lig01_i.tex"),
        new(34, "Stained glass, tall", "bg/ex3/01_nvt_n4/fld/n4fa/texture/n4fa_b1_lig02_i.tex"),
        new(35, "Stained glass, twin", "bg/ex3/01_nvt_n4/fld/n4fa/texture/n4fa_b1_lig03_i.tex"),
        new(36, "Leaf panes", "bg/ex4/01_nvt_n5/rad/n5r6/texture/n5r6_a1_all01_i.tex"),
        new(37, "Slatted shadow", "bg/ex2/03_ocn_o3/evt/o3e1/texture/o3e1_00_wind1_i.tex"),
        new(38, "Jade filigree", "bg/ffxiv/roc_r1/fld/r1fz/texture/r1fz_b1_lmk01_i.tex"),
        new(39, "Soft arches", "bg/ex1/01_roc_r2/dun/r2d2/texture/r2d2_a2_msk01_i.tex"),
        new(40, "Lattice lancet", "bg/ex1/01_roc_r2/evt/r2e3/texture/r2e3_a1_lmsk1_i.tex"),
        new(41, "Harbour windows", "bg/ffxiv/sea_s1/evt/s1e4/texture/s1e4_a0_wind1_i.tex"),
        new(42, "Grid wall", "bg/ffxiv/sea_s1/twn/s1ti/texture/s1ti_m0_wind2_i.tex"),
        new(43, "Soft blot", "bg/ex4/04_uvs_u5/fld/u5fa/texture/u5fa_a0_lit01_i.tex"),
        new(44, "Rose medallion", "bg/ex4/04_uvs_u5/fld/u5fb/texture/u5fb_a0_lit01_i.tex"),
        new(45, "Soft circle", "bg/ex4/04_uvs_u5/fld/u5fb/texture/u5fb_a0_lit02_i.tex"),
        new(46, "Barred arch", "bg/ffxiv/wil_w1/fld/w1f3/texture/w1f3_t1_lits1a_i.tex"),
        new(47, "Quatrefoil", "bg/ffxiv/wil_w1/twn/w1tg/texture/w1tg_a0_mtwd1_i.tex"),
        new(48, "Quatrefoil row", "bg/ffxiv/wil_w1/twn/w1ti/texture/w1ti_m0_mtwd1_i.tex"),
        new(49, "Soft panel", "bg/ex5/01_xkt_x6/dun/x6d2/texture/x6d2_u0_lsm01_i.tex"),
        new(50, "Blue cathedral", "bg/ex5/01_xkt_x6/dun/x6d5/texture/x6d5_a3_emv01_i.tex"),
        new(51, "Silhouette", "bg/ex5/01_xkt_x6/dun/x6d6/texture/x6d6_a2_lsm01_i.tex"),
        new(52, "Sparkles", "bg/ex5/02_ykt_y6/evt/y6e1/texture/y6e1_x1_lig01_i.tex"),
        new(53, "Soft panes", "bg/ex5/02_ykt_y6/evt/y6e3/texture/y6e3_00_wind1_i.tex"),
        new(54, "Cloud", "bg/ex2/05_zon_z3/rad/z3r1/texture/z3r1_a3_sky01_i.tex"),
        new(55, "Circle tracery", "bg/ex5/05_zon_z6/evt/z6e1/texture/z6e1_b1_gls01_i.tex"),
    ];

    private static readonly Dictionary<int, Gobo> ById = All.ToDictionary(gobo => gobo.Id);

    public static Gobo? Find(int id) => ById.GetValueOrDefault(id);

    // A pattern this build does not know is dropped rather than refused, so a newer host's scene still shows.
    public static int Known(int id) => ById.ContainsKey(id) ? id : 0;

    public static bool Takes(LightShape shape) => shape is LightShape.Spot or LightShape.Flat;
}
