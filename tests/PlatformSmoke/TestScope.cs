using System;

internal static class TestScope
{
    // Decide the mode before running any tests. Real desktop reads must be explicit.
    public static bool AllowsDesktop(string[] args)
    {
        bool desktop=false,synthetic=false;
        foreach(string arg in args)
        {
            if(arg=="--desktop")desktop=true;
            else if(arg=="--synthetic")synthetic=true;
            else if(arg.StartsWith("--render=",StringComparison.Ordinal)&&arg.Length>"--render=".Length){}
            else throw new ArgumentException("未知或无效的平台测试参数："+arg);
        }
        if(desktop&&synthetic)throw new ArgumentException("不能同时选择 --desktop 和 --synthetic。");
        return desktop;
    }
}
