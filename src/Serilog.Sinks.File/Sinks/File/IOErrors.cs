// Copyright 2013-2016 Serilog Contributors
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

namespace Serilog.Sinks.File;

static class IOErrors
{
    // `ERROR_SHARING_VIOLATION` and `ERROR_LOCK_VIOLATION`, as HRESULTs.
    const int WindowsSharingViolation = unchecked((int)0x80070020);
    const int WindowsLockViolation = unchecked((int)0x80070021);

    // On Unix, .NET reports a conflicting lock using the raw `EWOULDBLOCK` errno as the HRESULT. Each value
    // is `EDEADLK` on the other platform family, which isn't produced when opening files.
    const int LinuxWouldBlock = 11;
    const int BsdWouldBlock = 35;

    public static bool IsLockedFile(IOException ex)
    {
        return ex.HResult is WindowsSharingViolation or WindowsLockViolation or LinuxWouldBlock or BsdWouldBlock;
    }
}
