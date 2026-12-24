// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The entry point of the command line app. App does the work; this gives it the real console,
// network and environment.

using System;
using System.Net.Http;
using System.Text;

Console.OutputEncoding = Encoding.UTF8; // names can have accents
FoleyExperimental.Unlock(FoleyExperimental.DefaultFolder);
using var http = new HttpClient();
return await App.RunAsync(args, http, ApiKey.Default, UpdateCheck.Default(http),
                          SpeechCache.DefaultFolder, Console.In, Console.Out, Console.Error);
