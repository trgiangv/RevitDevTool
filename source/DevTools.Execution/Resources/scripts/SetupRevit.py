import os
import site
import sys

import clr

clr.AddReference("RevitAPI")
clr.AddReference("RevitAPIUI")
clr.AddReference("AdWindows")
clr.AddReference("UIFramework")
clr.AddReference("UIFrameworkServices")
clr.AddReference("RevitDevTool")
clr.AddReference("System.Runtime")

import System

if System.Environment.Version.Major >= 8:
    clr.AddReference("System.Console")
    clr.AddReference("System.Diagnostics.TraceSource")

site_packages = os.path.join(sys.prefix, "Lib", "site-packages")
if os.path.isdir(site_packages):
    site.addsitedir(site_packages)
